using System.Collections.Concurrent;
using System.Globalization;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Services;
using SkiaSharp;
using Xunit;

namespace FinalProject.Tests
{
    public class ImageSanitizerTests
    {
        private readonly SkiaImageSanitizer _sanitizer = new();

        [Fact]
        public async Task SanitizeAsync_ReencodesAllowedImageToWebp()
        {
            var png = CreatePng(32, 24);
            await using var stream = new MemoryStream(png);

            var result = await _sanitizer.SanitizeAsync(stream, png.Length);

            Assert.Equal(ImageSanitizationStatus.Succeeded, result.Status);
            Assert.NotNull(result.Image);
            Assert.Equal("image/webp", result.Image.ContentType);

            using var data = SKData.CreateCopy(result.Image.Content);
            using var codec = SKCodec.Create(data);
            Assert.NotNull(codec);
            Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        }

        [Fact]
        public async Task SanitizeAsync_RejectsInvalidImageData()
        {
            var bytes = "not an image"u8.ToArray();
            await using var stream = new MemoryStream(bytes);

            var result = await _sanitizer.SanitizeAsync(stream, bytes.Length);

            Assert.Equal(ImageSanitizationStatus.InvalidImage, result.Status);
        }

        [Fact]
        public async Task SanitizeAsync_RejectsImageDimensionsOverLimit()
        {
            var png = CreatePng(
                SkiaImageSanitizer.MaximumDimension + 1,
                1);
            await using var stream = new MemoryStream(png);

            var result = await _sanitizer.SanitizeAsync(stream, png.Length);

            Assert.Equal(ImageSanitizationStatus.DimensionsTooLarge, result.Status);
        }

        [Fact]
        public async Task SanitizeAsync_RejectsOversizedInputBeforeReading()
        {
            await using var stream = new MemoryStream();

            var result = await _sanitizer.SanitizeAsync(
                stream,
                SkiaImageSanitizer.MaximumFileSizeBytes + 1L);

            Assert.Equal(ImageSanitizationStatus.TooLarge, result.Status);
        }

        [Fact]
        public async Task SanitizeAsync_RejectsOversizedStreamEvenWhenDeclaredLengthIsSmall()
        {
            await using var stream = new MemoryStream(
                new byte[SkiaImageSanitizer.MaximumFileSizeBytes + 1]);

            var result = await _sanitizer.SanitizeAsync(stream, 1);

            Assert.Equal(ImageSanitizationStatus.TooLarge, result.Status);
        }

        private static byte[] CreatePng(int width, int height)
        {
            using var bitmap = new SKBitmap(new SKImageInfo(width, height));
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = new MemoryStream();
            data.SaveTo(stream);
            return stream.ToArray();
        }
    }

    public class ImageUploadServiceTests
    {
        [Fact]
        public async Task UploadItemImageAsync_RejectsItemOwnedByAnotherStore()
        {
            await using var context = CreateContext();
            context.Stores.AddRange(
                new Store { AccountId = "store-one", Name = "One" },
                new Store { AccountId = "store-two", Name = "Two" });
            var item = new Item
            {
                StoreId = "store-one",
                Name = "Soup",
                Price = 3
            };
            context.Items.Add(item);
            await context.SaveChangesAsync();

            var storage = new InMemoryFileStorage();
            var service = CreateService(context, storage);
            var file = CreateFormFile(CreatePng(16, 16), "../../unsafe.png");

            var result = await service.UploadItemImageAsync(
                "store-two",
                item.Id,
                file);

            Assert.Equal(ImageUploadStatus.NotFound, result.Status);
            Assert.Empty(storage.UploadedNames);
            Assert.Empty(await context.FileMetadata.ToListAsync());
        }

        [Fact]
        public async Task UploadCoverAsync_UsesGeneratedNameAndPersistsMetadata()
        {
            await using var context = CreateContext();
            context.Stores.Add(new Store
            {
                AccountId = "store-one",
                Name = "One"
            });
            await context.SaveChangesAsync();

            var storage = new InMemoryFileStorage();
            var service = CreateService(context, storage);
            var file = CreateFormFile(CreatePng(16, 16), "../../cover.png");

            var result = await service.UploadCoverAsync("store-one", file);

            var store = await context.Stores.SingleAsync();
            var metadata = await context.FileMetadata.SingleAsync();

            Assert.Equal(ImageUploadStatus.Succeeded, result.Status);
            Assert.Equal(metadata.Id, store.CoverImageFileId);
            Assert.Equal("store-one", metadata.OwnerStoreAccountId);
            Assert.Equal("image/webp", metadata.ContentType);
            Assert.Equal(StoredFileStatus.Active, metadata.Status);
            Assert.Matches(@"^images/[0-9a-f]{32}\.webp$", metadata.BlobName);
            Assert.Single(storage.UploadedNames);
            Assert.DoesNotContain("cover.png", metadata.BlobName);
        }

        [Fact]
        public async Task UploadCoverAsync_ReplacementQueuesPreviousBlobForCleanup()
        {
            await using var context = CreateContext();
            context.Stores.Add(new Store
            {
                AccountId = "store-one",
                Name = "One"
            });
            await context.SaveChangesAsync();

            var service = CreateService(context, new InMemoryFileStorage());
            var file = CreateFormFile(CreatePng(16, 16), "cover.png");

            await service.UploadCoverAsync("store-one", file);
            await service.UploadCoverAsync("store-one", file);

            var store = await context.Stores.SingleAsync();
            var files = await context.FileMetadata.ToListAsync();
            var activeFile = Assert.Single(
                files,
                file => file.Status == StoredFileStatus.Active);
            var pendingFile = Assert.Single(
                files,
                file => file.Status == StoredFileStatus.PendingDeletion);

            Assert.Equal(2, files.Count);
            Assert.NotEqual(activeFile.Id, pendingFile.Id);
            Assert.Equal(activeFile.Id, store.CoverImageFileId);
        }

        private static ApplicationDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(warnings =>
                    warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            return new ApplicationDbContext(options);
        }

        private static ImageUploadService CreateService(
            ApplicationDbContext context,
            InMemoryFileStorage storage)
        {
            return new ImageUploadService(
                context,
                storage,
                new SkiaImageSanitizer(),
                NullLogger<ImageUploadService>.Instance);
        }

        private static Microsoft.AspNetCore.Http.IFormFile CreateFormFile(
            byte[] content,
            string fileName)
        {
            var stream = new MemoryStream(content);
            return new Microsoft.AspNetCore.Http.FormFile(
                stream,
                0,
                content.Length,
                "file",
                fileName);
        }

        private static byte[] CreatePng(int width, int height)
        {
            using var bitmap = new SKBitmap(new SKImageInfo(width, height));
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = new MemoryStream();
            data.SaveTo(stream);
            return stream.ToArray();
        }

        private sealed class InMemoryFileStorage : IFileStorage
        {
            private readonly ConcurrentDictionary<string, byte[]> _files = new();

            public List<string> UploadedNames { get; } = new();

            public Task ValidateContainerIsPrivateAsync(
                CancellationToken cancellationToken = default)
            {
                return Task.CompletedTask;
            }

            public Task UploadAsync(
                string blobName,
                ReadOnlyMemory<byte> content,
                string contentType,
                CancellationToken cancellationToken = default)
            {
                _files[blobName] = content.ToArray();
                UploadedNames.Add(blobName);
                return Task.CompletedTask;
            }

            public Task<Uri> GetReadUriAsync(
                string blobName,
                CancellationToken cancellationToken = default)
            {
                return Task.FromResult(new Uri($"https://storage.test/{blobName}?sas=read"));
            }

            public Task DeleteIfExistsAsync(
                string blobName,
                CancellationToken cancellationToken = default)
            {
                _files.TryRemove(blobName, out _);
                return Task.CompletedTask;
            }
        }

        public class AzureBlobFileStorageTests
        {
            [Fact]
            public async Task GetReadUriAsync_CreatesShortLivedReadOnlyHttpsSas()
            {
                var client = new BlobServiceClient(
                    "DefaultEndpointsProtocol=https;" +
                    "AccountName=storageaccount;" +
                    "AccountKey=ZmFrZWtleQ==;" +
                    "EndpointSuffix=core.windows.net");
                var storage = new AzureBlobFileStorage(
                    client,
                    Options.Create(new AzureFileStorageOptions
                    {
                        ContainerName = "food-images",
                        ReadSasDurationMinutes = 15
                    }));

                var before = DateTimeOffset.UtcNow;
                var uri = await storage.GetReadUriAsync("images/test.webp");
                var query = QueryHelpers.ParseQuery(uri.Query);

                Assert.Equal(Uri.UriSchemeHttps, uri.Scheme);
                Assert.Equal("r", query["sp"].ToString());
                Assert.Equal("https", query["spr"].ToString());

                var expiresOn = DateTimeOffset.Parse(
                    query["se"].ToString(),
                    CultureInfo.InvariantCulture);

                Assert.InRange(
                    expiresOn,
                    before.AddMinutes(14),
                    before.AddMinutes(16));
            }
        }
    }
}
