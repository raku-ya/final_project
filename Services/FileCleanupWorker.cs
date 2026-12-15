using Azure;
using Microsoft.EntityFrameworkCore;
using FinalProject.Data;
using FinalProject.Models;

namespace FinalProject.Services
{
    public sealed class FileCleanupWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<FileCleanupWorker> _logger;

        public FileCleanupWorker(
            IServiceScopeFactory scopeFactory,
            ILogger<FileCleanupWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await ProcessBatchAsync(stoppingToken);
                }
                catch (Exception exception)
                {
                    _logger.LogError(
                        exception,
                        "A file cleanup batch failed and will be retried.");
                }
            }
        }

        private async Task ProcessBatchAsync(CancellationToken cancellationToken)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var context = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
            var fileStorage = scope.ServiceProvider
                .GetRequiredService<IFileStorage>();
            var staleUploadCutoff = DateTime.UtcNow.AddMinutes(-15);

            var pendingFiles = await context.FileMetadata
                .Where(file =>
                    file.Status == StoredFileStatus.PendingDeletion ||
                    (file.Status == StoredFileStatus.PendingUpload &&
                     file.CreatedAtUtc < staleUploadCutoff) ||
                    (file.Status == StoredFileStatus.Active &&
                     !context.Stores.Any(store =>
                         store.AccountId == file.OwnerStoreAccountId)))
                .OrderBy(file => file.CreatedAtUtc)
                .Take(100)
                .ToListAsync(cancellationToken);

            foreach (var file in pendingFiles)
            {
                var isReferenced = await context.Stores
                    .AnyAsync(store => store.CoverImageFileId == file.Id, cancellationToken)
                    || await context.Items
                        .AnyAsync(item => item.ImageFileId == file.Id, cancellationToken);

                if (isReferenced)
                {
                    _logger.LogCritical(
                        "File metadata {FileId} is marked for cleanup while still referenced; leaving it untouched.",
                        file.Id);
                    continue;
                }

                try
                {
                    await fileStorage.DeleteIfExistsAsync(
                        file.BlobName,
                        cancellationToken);
                }
                catch (RequestFailedException exception)
                {
                    _logger.LogError(
                        exception,
                        "Blob deletion failed for file metadata {FileId}; cleanup will retry.",
                        file.Id);
                    continue;
                }

                context.FileMetadata.Remove(file);

                try
                {
                    await context.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception)
                {
                    _logger.LogError(
                        exception,
                        "File metadata {FileId} could not be removed after blob deletion; cleanup will retry.",
                        file.Id);
                    context.Entry(file).State = EntityState.Detached;
                }
            }
        }
    }
}
