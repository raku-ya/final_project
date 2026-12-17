using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FinalProject.Tests;

public class HomeServiceTests
{
    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"HomeServiceTests_{Guid.NewGuid()}")
            .Options;

        return new ApplicationDbContext(options);
    }

    private static HomeService CreateService(ApplicationDbContext context, IFileStorage? fileStorage = null)
    {
        return new HomeService(
            context,
            fileStorage ?? new FakeFileStorage(),
            NullLogger<HomeService>.Instance);
    }

private sealed class FakeFileStorage : IFileStorage
    {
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
            => Task.CompletedTask;
    }

    private static Store CreateStore(
        string accountId,
        string name,
        StoreApprovalStatus status = StoreApprovalStatus.Approved,
        int? stallNumber = null,
        string? description = null)
    {
        return new Store
        {
            AccountId = accountId,
            Name = name,
            Description = description,
            StallNumber = stallNumber,
            ApprovalStatus = status
        };
    }

    private static Customer CreateCustomer(string accountId, string displayName = "Test Customer")
    {
        return new Customer
        {
            AccountId = accountId,
            DisplayName = displayName
        };
    }

    [Fact]
    public async Task GetStoreApprovalStatusAsync_ReturnsStatusWhenFound_NullWhenMissing()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(CreateStore("s1", "Lagoon Silog", StoreApprovalStatus.Pending));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.Equal(StoreApprovalStatus.Pending, await service.GetStoreApprovalStatusAsync("s1"));
        Assert.Null(await service.GetStoreApprovalStatusAsync("missing"));
    }

    [Fact]
    public async Task GetIndexViewModelAsync_OnlyReturnsApprovedStores()
    {
        await using var context = CreateDbContext();
        context.Stores.AddRange(
            CreateStore("s1", "Approved Stall", StoreApprovalStatus.Approved),
            CreateStore("s2", "Pending Stall", StoreApprovalStatus.Pending),
            CreateStore("s3", "Rejected Stall", StoreApprovalStatus.Rejected),
            CreateStore("s4", "Suspended Stall", StoreApprovalStatus.Suspended));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var vm = await service.GetIndexViewModelAsync(null, [], null);

        Assert.Single(vm.Stores);
        Assert.Equal("Approved Stall", vm.Stores[0].Name);
    }

    [Fact]
    public async Task GetIndexViewModelAsync_SearchMatchesNameDescriptionAndAvailableItemOnly()
    {
        await using var context = CreateDbContext();
        var sName = CreateStore("s1", "Tapsi Hub", description: "Rice meals");
        var sDesc = CreateStore("s2", "Kuya Ben", description: "Best Tapsilog in town");
        var sAvailItem = CreateStore("s3", "Corner Stall");
        sAvailItem.Items.Add(new Item { Name = "Special Tapsilog", Price = 85m, IsAvailable = true });
        var sUnavailItem = CreateStore("s4", "Hidden Stall");
        sUnavailItem.Items.Add(new Item { Name = "Tapsilog Combo", Price = 95m, IsAvailable = false });

        context.Stores.AddRange(sName, sDesc, sAvailItem, sUnavailItem);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var vm = await service.GetIndexViewModelAsync("  Tapsi  ", [], null);

        Assert.Equal("Tapsi", vm.SearchTerm);
        Assert.Equal(3, vm.Stores.Count);
        Assert.DoesNotContain(vm.Stores, s => s.Id == "s4");
    }

    [Fact]
    public async Task GetIndexViewModelAsync_CategoryFilters_AndOrExcludeInvalidAndDuplicate()
    {
        await using var context = CreateDbContext();
        var silog = new Category { Id = 1, Name = "Silog" };
        var drinks = new Category { Id = 2, Name = "Drinks" };
        var spicy = new Category { Id = 3, Name = "Spicy" };
        context.Categories.AddRange(silog, drinks, spicy);

        var s1 = CreateStore("s1", "Both");
        s1.StoreCategories.Add(new StoreCategory { StoreId = "s1", CategoryId = 1 });
        s1.StoreCategories.Add(new StoreCategory { StoreId = "s1", CategoryId = 2 });

        var s2 = CreateStore("s2", "Silog Only");
        s2.StoreCategories.Add(new StoreCategory { StoreId = "s2", CategoryId = 1 });

        var s3 = CreateStore("s3", "Drinks And Spicy");
        s3.StoreCategories.Add(new StoreCategory { StoreId = "s3", CategoryId = 2 });
        s3.StoreCategories.Add(new StoreCategory { StoreId = "s3", CategoryId = 3 });

        context.Stores.AddRange(s1, s2, s3);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        // OR mode with invalid tokens and duplicate category id (first entry wins)
        var orVm = await service.GetIndexViewModelAsync(
            null,
            ["include:1", "exclude:1", "include:2", "invalid", "include:0", "maybe:2", null],
            "invalid-mode");

        Assert.Equal("or", orVm.CategoryMatchMode);
        Assert.Equal(3, orVm.Stores.Count);
        Assert.Equal("include", orVm.Categories.Single(c => c.Id == 1).Selection);

        // AND mode
        var andVm = await service.GetIndexViewModelAsync(null, ["include:1", "include:2"], "AND");
        Assert.Equal("and", andVm.CategoryMatchMode);
        Assert.Single(andVm.Stores);
        Assert.Equal("s1", andVm.Stores[0].Id);

        // Exclude mode
        var excludeVm = await service.GetIndexViewModelAsync(null, ["include:2", "exclude:3"], "or");
        Assert.Single(excludeVm.Stores);
        Assert.Equal("s1", excludeVm.Stores[0].Id);
    }

    [Fact]
    public async Task GetIndexViewModelAsync_SortsByNameRatingAndStall()
    {
        await using var context = CreateDbContext();
        var c1 = CreateCustomer("c1", "A");
        var c2 = CreateCustomer("c2", "B");
        context.Customers.AddRange(c1, c2);

        var alpha = CreateStore("s1", "Alpha", stallNumber: 3);
        alpha.Ratings.Add(new StoreRating { StoreId = "s1", CustomerId = "c1", Score = 3, CreatedAt = DateTime.UtcNow });

        var beta = CreateStore("s2", "Beta", stallNumber: 1);
        beta.Ratings.Add(new StoreRating { StoreId = "s2", CustomerId = "c1", Score = 5, CreatedAt = DateTime.UtcNow });
        beta.Ratings.Add(new StoreRating { StoreId = "s2", CustomerId = "c2", Score = 5, CreatedAt = DateTime.UtcNow });

        var gamma = CreateStore("s3", "Gamma", stallNumber: null);

        context.Stores.AddRange(alpha, beta, gamma);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var byName = await service.GetIndexViewModelAsync(null, [], null, "unknown");
        Assert.Equal("name", byName.SortBy);
        Assert.Equal(["Alpha", "Beta", "Gamma"], byName.Stores.Select(s => s.Name).ToArray());

        var byRating = await service.GetIndexViewModelAsync(null, [], null, "rating");
        Assert.Equal("rating", byRating.SortBy);
        Assert.Equal(["Beta", "Alpha", "Gamma"], byRating.Stores.Select(s => s.Name).ToArray());

        var byStall = await service.GetIndexViewModelAsync(null, [], null, "stall");
        Assert.Equal("stall", byStall.SortBy);
        Assert.Equal(["Beta", "Alpha", "Gamma"], byStall.Stores.Select(s => s.Name).ToArray());
    }

    [Fact]
    public async Task GetIndexViewModelAsync_ComputesPriceRangeFromAvailableItemsAndActiveCoverImage()
    {
        await using var context = CreateDbContext();
        var cover = new FileMetadata { BlobName = "cover.jpg", Status = StoredFileStatus.Active };
        var store = CreateStore("s1", "Meal Box");
        store.CoverImageFile = cover;
        store.Items.Add(new Item { Name = "Budget", Price = 50m, IsAvailable = true });
        store.Items.Add(new Item { Name = "Premium", Price = 120m, IsAvailable = true });
        store.Items.Add(new Item { Name = "Sold Out", Price = 10m, IsAvailable = false });

        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var vm = await service.GetIndexViewModelAsync(null, [], null);
        var result = Assert.Single(vm.Stores);

        Assert.Equal(50m, result.MinPrice);
        Assert.Equal(120m, result.MaxPrice);
        Assert.Equal("https://example.test/files/cover.jpg", result.CoverImageUrl);
    }

    [Fact]
    public async Task GetStoreDetailsAsync_ReturnsNullForMissingOrUnapprovedStore()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(CreateStore("s1", "Pending", StoreApprovalStatus.Pending));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.Null(await service.GetStoreDetailsAsync("missing", null));
        Assert.Null(await service.GetStoreDetailsAsync("s1", null));
    }

    [Fact]
    public async Task GetStoreDetailsAsync_FiltersUnavailableItemsAndPopulatesMyRating()
    {
        await using var context = CreateDbContext();
        var c1 = CreateCustomer("c1", "Alice");
        var c2 = CreateCustomer("c2", "Bob");
        context.Customers.AddRange(c1, c2);

        var store = CreateStore("s1", "Lagoon Eats");
        store.Items.Add(new Item { Name = "Adobo", Price = 75m, IsAvailable = true });
        store.Items.Add(new Item { Name = "OutOfStock", Price = 99m, IsAvailable = false });
        store.Ratings.Add(new StoreRating
        {
            StoreId = "s1",
            CustomerId = "c1",
            Score = 5,
            Comment = "Great!",
            CreatedAt = DateTime.UtcNow.AddMinutes(-10)
        });
        store.Ratings.Add(new StoreRating
        {
            StoreId = "s1",
            CustomerId = "c2",
            Score = 3,
            Comment = "Okay",
            CreatedAt = DateTime.UtcNow
        });

        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var details = await service.GetStoreDetailsAsync("s1", "c1");

        Assert.NotNull(details);
        Assert.Single(details!.Items);
        Assert.Equal("Adobo", details.Items[0].Name);
        Assert.Equal(4.0, details.AverageRating);
        Assert.Equal(2, details.RatingCount);
        Assert.NotNull(details.MyRating);
        Assert.Equal(5, details.MyRating!.Score);
        Assert.Equal("Great!", details.MyRating.Comment);
        Assert.Equal("Bob", details.Ratings[0].CustomerName);
    }

    [Fact]
    public async Task SaveRatingAsync_ReturnsStoreNotFound_WhenMissingOrUnapproved()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(CreateStore("s1", "Pending", StoreApprovalStatus.Pending));
        context.Customers.Add(CreateCustomer("c1"));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.Equal(RatingSaveResult.StoreNotFound, await service.SaveRatingAsync("missing", "c1", 5, "hi"));
        Assert.Equal(RatingSaveResult.StoreNotFound, await service.SaveRatingAsync("s1", "c1", 5, "hi"));
    }

    [Fact]
    public async Task SaveRatingAsync_ReturnsCustomerNotFound_WhenCustomerMissing()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(CreateStore("s1", "Approved"));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.Equal(RatingSaveResult.CustomerNotFound, await service.SaveRatingAsync("s1", "missing", 4, "good"));
    }

    [Fact]
    public async Task SaveRatingAsync_CreatesAndUpdatesRating_WithCommentNormalization()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(CreateStore("s1", "Approved"));
        context.Customers.Add(CreateCustomer("c1"));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var firstSave = await service.SaveRatingAsync("s1", "c1", 4, "   Solid meal   ");
        Assert.Equal(RatingSaveResult.Saved, firstSave);

        var rating = await context.StoreRatings.SingleAsync();
        Assert.Equal(4, rating.Score);
        Assert.Equal("Solid meal", rating.Comment);
        Assert.Null(rating.UpdatedAt);

        var secondSave = await service.SaveRatingAsync("s1", "c1", 5, "   ");
        Assert.Equal(RatingSaveResult.Saved, secondSave);

        var updated = await context.StoreRatings.SingleAsync();
        Assert.Equal(5, updated.Score);
        Assert.Null(updated.Comment);
        Assert.NotNull(updated.UpdatedAt);
    }
}