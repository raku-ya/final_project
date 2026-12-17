using System.Reflection;
using Azure;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinalProject.Tests;

public class FileCleanupWorkerTests
{
    private sealed class TestFixture : IAsyncDisposable
    {
        public ServiceProvider Provider { get; }
        public FakeFileStorage Storage { get; }
        public FileCleanupWorker Worker { get; }
        private readonly string _dbName = $"FileCleanupWorkerTests_{Guid.NewGuid()}";

        public TestFixture()
        {
            Storage = new FakeFileStorage();
            var services = new ServiceCollection();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(_dbName));
            services.AddSingleton<IFileStorage>(Storage);

            Provider = services.BuildServiceProvider();
            Worker = new FileCleanupWorker(
                Provider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<FileCleanupWorker>.Instance);
        }

        public ApplicationDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(_dbName)
                .Options;
            return new ApplicationDbContext(options);
        }

        public async Task RunBatchAsync()
        {
            var method = typeof(FileCleanupWorker).GetMethod(
                "ProcessBatchAsync",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(method);
            var task = (Task)method!.Invoke(Worker, [CancellationToken.None])!;
            await task;
        }

        public ValueTask DisposeAsync() => Provider.DisposeAsync();
    }

    private sealed class FakeFileStorage : IFileStorage
    {
        public List<string> DeletedBlobs { get; } = [];
        public HashSet<string> FailingBlobs { get; } = [];

        public Task ValidateContainerIsPrivateAsync(CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task UploadAsync(
            string blobName,
            ReadOnlyMemory<byte> content,
            string contentType,
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<Uri> GetReadUriAsync(
            string blobName,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new Uri($"https://example.test/files/{blobName}"));

        public Task DeleteIfExistsAsync(
            string blobName,
            CancellationToken cancellationToken = default)
        {
            if (FailingBlobs.Contains(blobName))
                throw new RequestFailedException(500, "Simulated Azure failure");

            DeletedBlobs.Add(blobName);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ProcessBatchAsync_DeletesUnreferencedPendingDeletionFile()
    {
        await using var fx = new TestFixture();
        await using (var db = fx.CreateDbContext())
        {
            db.FileMetadata.Add(new FileMetadata
            {
                BlobName = "deleted.jpg",
                Status = StoredFileStatus.PendingDeletion,
                OwnerStoreAccountId = "s1",
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.Equal(["deleted.jpg"], fx.Storage.DeletedBlobs);
        await using var verify = fx.CreateDbContext();
        Assert.Empty(await verify.FileMetadata.ToListAsync());
    }

    [Fact]
    public async Task ProcessBatchAsync_DeletesStalePendingUpload_KeepsFreshPendingUpload()
    {
        await using var fx = new TestFixture();
        await using (var db = fx.CreateDbContext())
        {
            db.FileMetadata.AddRange(
                new FileMetadata
                {
                    BlobName = "stale-upload.jpg",
                    Status = StoredFileStatus.PendingUpload,
                    OwnerStoreAccountId = "s1",
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-20)
                },
                new FileMetadata
                {
                    BlobName = "fresh-upload.jpg",
                    Status = StoredFileStatus.PendingUpload,
                    OwnerStoreAccountId = "s1",
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-5)
                });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.Equal(["stale-upload.jpg"], fx.Storage.DeletedBlobs);
        await using var verify = fx.CreateDbContext();
        var remaining = await verify.FileMetadata.Select(f => f.BlobName).ToListAsync();
        Assert.Equal(["fresh-upload.jpg"], remaining);
    }

    [Fact]
    public async Task ProcessBatchAsync_DeletesOrphanedActiveFile_KeepsOwnedActiveFile()
    {
        await using var fx = new TestFixture();
        await using (var db = fx.CreateDbContext())
        {
            db.Stores.Add(new Store { AccountId = "existing-store", Name = "Lagoon Stall" });
            db.FileMetadata.AddRange(
                new FileMetadata
                {
                    BlobName = "orphan.jpg",
                    Status = StoredFileStatus.Active,
                    OwnerStoreAccountId = "deleted-store",
                    CreatedAtUtc = DateTime.UtcNow
                },
                new FileMetadata
                {
                    BlobName = "owned.jpg",
                    Status = StoredFileStatus.Active,
                    OwnerStoreAccountId = "existing-store",
                    CreatedAtUtc = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.Equal(["orphan.jpg"], fx.Storage.DeletedBlobs);
        await using var verify = fx.CreateDbContext();
        var remaining = await verify.FileMetadata.Select(f => f.BlobName).ToListAsync();
        Assert.Equal(["owned.jpg"], remaining);
    }

    [Fact]
    public async Task ProcessBatchAsync_LeavesReferencedFilesUntouched()
    {
        await using var fx = new TestFixture();
        var coverFile = new FileMetadata
        {
            Id = Guid.NewGuid(),
            BlobName = "cover-ref.jpg",
            Status = StoredFileStatus.PendingDeletion,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };
        var itemFile = new FileMetadata
        {
            Id = Guid.NewGuid(),
            BlobName = "item-ref.jpg",
            Status = StoredFileStatus.PendingDeletion,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };

        await using (var db = fx.CreateDbContext())
        {
            db.FileMetadata.AddRange(coverFile, itemFile);
            db.Stores.Add(new Store
            {
                AccountId = "s1",
                Name = "Lagoon Stall",
                CoverImageFileId = coverFile.Id
            });
            db.Items.Add(new Item
            {
                StoreId = "s1",
                Name = "Adobo",
                Price = 75m,
                ImageFileId = itemFile.Id
            });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.Empty(fx.Storage.DeletedBlobs);
        await using var verify = fx.CreateDbContext();
        Assert.Equal(2, await verify.FileMetadata.CountAsync());
    }

    [Fact]
    public async Task ProcessBatchAsync_KeepsMetadataWhenBlobDeleteFails_AndContinuesBatch()
    {
        await using var fx = new TestFixture();
        fx.Storage.FailingBlobs.Add("fail.jpg");

        await using (var db = fx.CreateDbContext())
        {
            db.FileMetadata.AddRange(
                new FileMetadata
                {
                    BlobName = "fail.jpg",
                    Status = StoredFileStatus.PendingDeletion,
                    OwnerStoreAccountId = "s1",
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-2)
                },
                new FileMetadata
                {
                    BlobName = "ok.jpg",
                    Status = StoredFileStatus.PendingDeletion,
                    OwnerStoreAccountId = "s1",
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-1)
                });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.Equal(["ok.jpg"], fx.Storage.DeletedBlobs);
        await using var verify = fx.CreateDbContext();
        var remaining = await verify.FileMetadata.Select(f => f.BlobName).ToListAsync();
        Assert.Equal(["fail.jpg"], remaining);
    }
}