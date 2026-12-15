using System.Data;
using System.Data.Common;
using Azure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using FinalProject.Data;
using FinalProject.Models;

namespace FinalProject.Services
{
    public sealed class ImageUploadService : IImageUploadService
    {
        private readonly ApplicationDbContext _context;
        private readonly IFileStorage _fileStorage;
        private readonly IImageSanitizer _imageSanitizer;
        private readonly ILogger<ImageUploadService> _logger;

        public ImageUploadService(
            ApplicationDbContext context,
            IFileStorage fileStorage,
            IImageSanitizer imageSanitizer,
            ILogger<ImageUploadService> logger)
        {
            _context = context;
            _fileStorage = fileStorage;
            _imageSanitizer = imageSanitizer;
            _logger = logger;
        }

        public Task<ImageUploadResult> UploadCoverAsync(
            string ownerStoreAccountId,
            IFormFile? file,
            CancellationToken cancellationToken = default)
        {
            return UploadAsync(
                ownerStoreAccountId,
                file,
                isCover: true,
                itemId: null,
                cancellationToken);
        }

        public Task<ImageUploadResult> UploadItemImageAsync(
            string ownerStoreAccountId,
            long itemId,
            IFormFile? file,
            CancellationToken cancellationToken = default)
        {
            return UploadAsync(
                ownerStoreAccountId,
                file,
                isCover: false,
                itemId,
                cancellationToken);
        }

        public Task<ImageUploadResult> RemoveCoverAsync(
            string ownerStoreAccountId,
            CancellationToken cancellationToken = default)
        {
            return RemoveAsync(
                ownerStoreAccountId,
                isCover: true,
                itemId: null,
                cancellationToken);
        }

        public Task<ImageUploadResult> RemoveItemImageAsync(
            string ownerStoreAccountId,
            long itemId,
            CancellationToken cancellationToken = default)
        {
            return RemoveAsync(
                ownerStoreAccountId,
                isCover: false,
                itemId,
                cancellationToken);
        }

        private async Task<ImageUploadResult> UploadAsync(
            string ownerStoreAccountId,
            IFormFile? file,
            bool isCover,
            long? itemId,
            CancellationToken cancellationToken)
        {
            if (file == null || file.Length == 0)
                return new ImageUploadResult(ImageUploadStatus.InvalidImage);

            if (file.Length > SkiaImageSanitizer.MaximumFileSizeBytes)
                return new ImageUploadResult(ImageUploadStatus.FileTooLarge);

            var targetExists = isCover
                ? await _context.Stores.AnyAsync(
                    store => store.AccountId == ownerStoreAccountId,
                    cancellationToken)
                : await _context.Items.AnyAsync(
                    item => item.Id == itemId &&
                            item.StoreId == ownerStoreAccountId,
                    cancellationToken);

            if (!targetExists)
                return new ImageUploadResult(ImageUploadStatus.NotFound);

            ImageSanitizationResult sanitized;
            await using (var input = file.OpenReadStream())
            {
                sanitized = await _imageSanitizer.SanitizeAsync(
                    input,
                    file.Length,
                    cancellationToken);
            }

            if (sanitized.Status == ImageSanitizationStatus.TooLarge ||
                sanitized.Status == ImageSanitizationStatus.SanitizedFileTooLarge)
            {
                return new ImageUploadResult(ImageUploadStatus.FileTooLarge);
            }

            if (sanitized.Status != ImageSanitizationStatus.Succeeded ||
                sanitized.Image == null)
            {
                return new ImageUploadResult(ImageUploadStatus.InvalidImage);
            }

            var fileId = Guid.NewGuid();
            var metadata = new FileMetadata
            {
                Id = fileId,
                OwnerStoreAccountId = ownerStoreAccountId,
                BlobName = $"images/{fileId:N}.webp",
                ContentType = sanitized.Image.ContentType,
                SizeBytes = sanitized.Image.Content.Length,
                Status = StoredFileStatus.PendingUpload,
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.FileMetadata.Add(metadata);
            await _context.SaveChangesAsync(cancellationToken);

            try
            {
                await _fileStorage.UploadAsync(
                    metadata.BlobName,
                    sanitized.Image.Content,
                    metadata.ContentType,
                    cancellationToken);
            }
            catch (RequestFailedException exception)
            {
                _logger.LogError(
                    exception,
                    "Azure Blob Storage upload failed for file metadata {FileId}.",
                    fileId);
                await MarkPendingDeletionAsync(fileId, cancellationToken);
                return new ImageUploadResult(ImageUploadStatus.StorageFailed);
            }

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                var target = isCover
                    ? await _context.Stores
                        .FirstOrDefaultAsync(
                            store => store.AccountId == ownerStoreAccountId,
                            cancellationToken)
                    : null;

                var item = isCover
                    ? null
                    : await _context.Items
                        .FirstOrDefaultAsync(
                            candidate => candidate.Id == itemId &&
                                         candidate.StoreId == ownerStoreAccountId,
                            cancellationToken);

                if (target == null && item == null)
                {
                    metadata.Status = StoredFileStatus.PendingDeletion;
                    await _context.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return new ImageUploadResult(ImageUploadStatus.NotFound);
                }

                var previousFileId = isCover
                    ? target!.CoverImageFileId
                    : item!.ImageFileId;

                if (previousFileId.HasValue)
                {
                    var previousFile = await _context.FileMetadata
                        .FirstOrDefaultAsync(
                            existing => existing.Id == previousFileId.Value,
                            cancellationToken);

                    if (previousFile != null)
                    {
                        if (previousFile.OwnerStoreAccountId != ownerStoreAccountId)
                        {
                            _logger.LogError(
                                "Image metadata {FileId} is attached to a different store than its target.",
                                previousFile.Id);
                            metadata.Status = StoredFileStatus.PendingDeletion;
                            await _context.SaveChangesAsync(cancellationToken);
                            await transaction.CommitAsync(cancellationToken);
                            return new ImageUploadResult(ImageUploadStatus.StorageFailed);
                        }

                        previousFile.Status = StoredFileStatus.PendingDeletion;
                    }
                }

                metadata.Status = StoredFileStatus.Active;

                if (isCover)
                    target!.CoverImageFileId = fileId;
                else
                    item!.ImageFileId = fileId;

                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return new ImageUploadResult(ImageUploadStatus.Succeeded);
            }
            catch (Exception exception) when (
                exception is DbUpdateException or DbException)
            {
                _logger.LogError(
                    exception,
                    "Database operation failed while attaching image metadata {FileId}.",
                    fileId);
                await MarkPendingDeletionAsync(fileId, cancellationToken);
                return new ImageUploadResult(ImageUploadStatus.StorageFailed);
            }
        }

        private async Task<ImageUploadResult> RemoveAsync(
            string ownerStoreAccountId,
            bool isCover,
            long? itemId,
            CancellationToken cancellationToken)
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            var store = isCover
                ? await _context.Stores
                    .FirstOrDefaultAsync(
                        candidate => candidate.AccountId == ownerStoreAccountId,
                        cancellationToken)
                : null;

            var item = isCover
                ? null
                : await _context.Items
                    .FirstOrDefaultAsync(
                        candidate => candidate.Id == itemId &&
                                     candidate.StoreId == ownerStoreAccountId,
                        cancellationToken);

            if (store == null && item == null)
                return new ImageUploadResult(ImageUploadStatus.NotFound);

            var fileId = isCover
                ? store!.CoverImageFileId
                : item!.ImageFileId;

            if (isCover)
                store!.CoverImageFileId = null;
            else
                item!.ImageFileId = null;

            if (fileId.HasValue)
            {
                var metadata = await _context.FileMetadata
                    .FirstOrDefaultAsync(
                        file => file.Id == fileId.Value &&
                                file.OwnerStoreAccountId == ownerStoreAccountId,
                        cancellationToken);

                if (metadata != null)
                    metadata.Status = StoredFileStatus.PendingDeletion;
            }

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new ImageUploadResult(ImageUploadStatus.Succeeded);
        }

        private async Task MarkPendingDeletionAsync(
            Guid fileId,
            CancellationToken cancellationToken)
        {
            try
            {
                _context.ChangeTracker.Clear();
                var metadata = await _context.FileMetadata
                    .FirstOrDefaultAsync(
                        file => file.Id == fileId,
                        cancellationToken);

                if (metadata == null)
                    return;

                metadata.Status = StoredFileStatus.PendingDeletion;
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception)
            {
                _logger.LogError(
                    exception,
                    "Failed to queue image metadata {FileId} for blob cleanup; its pending-upload status will be retried.",
                    fileId);
            }
            catch (DbException exception)
            {
                _logger.LogError(
                    exception,
                    "Failed to queue image metadata {FileId} for blob cleanup; its pending-upload status will be retried.",
                    fileId);
            }
        }
    }
}
