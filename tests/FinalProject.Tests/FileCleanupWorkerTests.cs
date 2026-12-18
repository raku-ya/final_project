using System.Reflection;
using Azure;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinalProject.Tests;

[TestFixture]
public class FileCleanupWorkerTests
{
    private static async Task SeedAccountsAsync(ApplicationDbContext context, params string[] ids)
    {
        foreach (var id in ids)
        {
            if (!await context.Users.AnyAsync(u => u.Id == id))
            {
                context.Users.Add(new Account
                {
                    Id = id,
                    UserName = $"{id}@example.com",
                    NormalizedUserName = $"{id}@EXAMPLE.COM",
                    Email = $"{id}@example.com",
                    NormalizedEmail = $"{id}@EXAMPLE.COM",
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        await context.SaveChangesAsync();
    }

    private sealed class WorkerHarness : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        public ServiceProvider Provider { get; }
        public StubFileStorage Storage { get; }
        public FileCleanupWorker Worker { get; }

        private WorkerHarness(SqliteConnection connection, ServiceProvider provider, StubFileStorage storage, FileCleanupWorker worker)
        {
            _connection = connection;
            Provider = provider;
            Storage = storage;
            Worker = worker;
        }

        public static async Task<WorkerHarness> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var storage = new StubFileStorage();
            var services = new ServiceCollection();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(connection));
            services.AddSingleton<IFileStorage>(storage);

            var provider = services.BuildServiceProvider();

            var harness = new WorkerHarness(
                connection,
                provider,
                storage,
                new FileCleanupWorker(
                    provider.GetRequiredService<IServiceScopeFactory>(),
                    NullLogger<FileCleanupWorker>.Instance));

            await using var context = harness.CreateDbContext();
            await context.Database.EnsureCreatedAsync();

            return harness;
        }

        public ApplicationDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(_connection)
                .Options;
            return new ApplicationDbContext(options);
        }

        public async Task RunBatchAsync()
        {
            var method = typeof(FileCleanupWorker).GetMethod(
                "ProcessBatchAsync",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.That(method, Is.Not.Null);
            var task = (Task)method!.Invoke(Worker, [CancellationToken.None])!;
            await task;
        }

        public async ValueTask DisposeAsync()
        {
            await Provider.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class StubFileStorage : IFileStorage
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

    [Test]
    public async Task ProcessBatchAsync_DeletesUnreferencedPendingDeletionFile()
    {
        await using var fx = await WorkerHarness.CreateAsync();
        await using (var db = fx.CreateDbContext())
        {
            db.FileMetadata.Add(new FileMetadata
            {
                BlobName = "deleted.jpg",
                ContentType = "image/webp",
                SizeBytes = 1024,
                Status = StoredFileStatus.PendingDeletion,
                OwnerStoreAccountId = "s1",
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.That(fx.Storage.DeletedBlobs, Is.EqualTo(new[] { "deleted.jpg" }));
        await using var verify = fx.CreateDbContext();
        Assert.That(await verify.FileMetadata.ToListAsync(), Is.Empty);
    }

    [Test]
    public async Task ProcessBatchAsync_DeletesStalePendingUpload_KeepsFreshPendingUpload()
    {
        await using var fx = await WorkerHarness.CreateAsync();
        await using (var db = fx.CreateDbContext())
        {
            db.FileMetadata.AddRange(
                new FileMetadata
                {
                    BlobName = "stale-upload.jpg",
                    ContentType = "image/webp",
                    SizeBytes = 1024,
                    Status = StoredFileStatus.PendingUpload,
                    OwnerStoreAccountId = "s1",
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-20)
                },
                new FileMetadata
                {
                    BlobName = "fresh-upload.jpg",
                    ContentType = "image/webp",
                    SizeBytes = 1024,
                    Status = StoredFileStatus.PendingUpload,
                    OwnerStoreAccountId = "s1",
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-5)
                });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.That(fx.Storage.DeletedBlobs, Is.EqualTo(new[] { "stale-upload.jpg" }));
        await using var verify = fx.CreateDbContext();
        var remaining = await verify.FileMetadata.Select(f => f.BlobName).ToListAsync();
        Assert.That(remaining, Is.EqualTo(new[] { "fresh-upload.jpg" }));
    }

    [Test]
    public async Task ProcessBatchAsync_DeletesOrphanedActiveFile_KeepsOwnedActiveFile()
    {
        await using var fx = await WorkerHarness.CreateAsync();
        await using (var db = fx.CreateDbContext())
        {
            await SeedAccountsAsync(db, "existing-store");
            db.Stores.Add(new Store { AccountId = "existing-store", Name = "Lagoon Stall" });
            db.FileMetadata.AddRange(
                new FileMetadata
                {
                    BlobName = "orphan.jpg",
                    ContentType = "image/webp",
                    SizeBytes = 1024,
                    Status = StoredFileStatus.Active,
                    OwnerStoreAccountId = "deleted-store",
                    CreatedAtUtc = DateTime.UtcNow
                },
                new FileMetadata
                {
                    BlobName = "owned.jpg",
                    ContentType = "image/webp",
                    SizeBytes = 1024,
                    Status = StoredFileStatus.Active,
                    OwnerStoreAccountId = "existing-store",
                    CreatedAtUtc = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.That(fx.Storage.DeletedBlobs, Is.EqualTo(new[] { "orphan.jpg" }));
        await using var verify = fx.CreateDbContext();
        var remaining = await verify.FileMetadata.Select(f => f.BlobName).ToListAsync();
        Assert.That(remaining, Is.EqualTo(new[] { "owned.jpg" }));
    }

    [Test]
    public async Task ProcessBatchAsync_LeavesReferencedFilesUntouched()
    {
        await using var fx = await WorkerHarness.CreateAsync();
        var coverFile = new FileMetadata
        {
            Id = Guid.NewGuid(),
            BlobName = "cover-ref.jpg",
            ContentType = "image/webp",
            SizeBytes = 1024,
            Status = StoredFileStatus.PendingDeletion,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };
        var itemFile = new FileMetadata
        {
            Id = Guid.NewGuid(),
            BlobName = "item-ref.jpg",
            ContentType = "image/webp",
            SizeBytes = 1024,
            Status = StoredFileStatus.PendingDeletion,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };

        await using (var db = fx.CreateDbContext())
        {
            await SeedAccountsAsync(db, "s1");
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

        Assert.That(fx.Storage.DeletedBlobs, Is.Empty);
        await using var verify = fx.CreateDbContext();
        Assert.That(await verify.FileMetadata.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task ProcessBatchAsync_KeepsMetadataWhenBlobDeleteFails_AndContinuesBatch()
    {
        await using var fx = await WorkerHarness.CreateAsync();
        fx.Storage.FailingBlobs.Add("fail.jpg");

        await using (var db = fx.CreateDbContext())
        {
            db.FileMetadata.AddRange(
                new FileMetadata
                {
                    BlobName = "fail.jpg",
                    ContentType = "image/webp",
                    SizeBytes = 1024,
                    Status = StoredFileStatus.PendingDeletion,
                    OwnerStoreAccountId = "s1",
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-2)
                },
                new FileMetadata
                {
                    BlobName = "ok.jpg",
                    ContentType = "image/webp",
                    SizeBytes = 1024,
                    Status = StoredFileStatus.PendingDeletion,
                    OwnerStoreAccountId = "s1",
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(-1)
                });
            await db.SaveChangesAsync();
        }

        await fx.RunBatchAsync();

        Assert.That(fx.Storage.DeletedBlobs, Is.EqualTo(new[] { "ok.jpg" }));
        await using var verify = fx.CreateDbContext();
        var remaining = await verify.FileMetadata.Select(f => f.BlobName).ToListAsync();
        Assert.That(remaining, Is.EqualTo(new[] { "fail.jpg" }));
    }
}