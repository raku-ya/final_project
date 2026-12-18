using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Services;
using FinalProject.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinalProject.Tests;

[TestFixture]
public class HomeServiceTests
{
    private static HomeService CreateService(ApplicationDbContext context, IFileStorage? fileStorage = null)
    {
        return new HomeService(
            context,
            fileStorage ?? new FakeFileStorage(),
            NullLogger<HomeService>.Instance,
            TimeProvider.System);
    }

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

    [Test]
    public async Task GetStoreApprovalStatusAsync_ReturnsStatusWhenFound_NullWhenMissing()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(CreateStore("s1", "Lagoon Silog", StoreApprovalStatus.Pending));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.That(await service.GetStoreApprovalStatusAsync("s1"), Is.EqualTo(StoreApprovalStatus.Pending));
        Assert.That(await service.GetStoreApprovalStatusAsync("missing"), Is.Null);
    }

    [Test]
    public async Task GetIndexViewModelAsync_OnlyReturnsApprovedStores()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1", "s2", "s3", "s4");

        context.Stores.AddRange(
            CreateStore("s1", "Approved Stall", StoreApprovalStatus.Approved),
            CreateStore("s2", "Pending Stall", StoreApprovalStatus.Pending),
            CreateStore("s3", "Rejected Stall", StoreApprovalStatus.Rejected),
            CreateStore("s4", "Suspended Stall", StoreApprovalStatus.Suspended));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var vm = await service.GetIndexViewModelAsync(null, [], null);

        Assert.That(vm.Stores, Has.Count.EqualTo(1));
        Assert.That(vm.Stores[0].Name, Is.EqualTo("Approved Stall"));
    }

    [Test]
    public async Task GetIndexViewModelAsync_SearchMatchesNameDescriptionAndAvailableItemOnly()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1", "s2", "s3", "s4");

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

        Assert.That(vm.SearchTerm, Is.EqualTo("Tapsi"));
        Assert.That(vm.Stores, Has.Count.EqualTo(3));
        Assert.That(vm.Stores.Any(s => s.Id == "s4"), Is.False);
    }

    [Test]
    public async Task GetIndexViewModelAsync_CategoryFilters_AndOrExcludeInvalidAndDuplicate()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1", "s2", "s3");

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

        Assert.That(orVm.CategoryMatchMode, Is.EqualTo("or"));
        Assert.That(orVm.Stores, Has.Count.EqualTo(3));
        Assert.That(orVm.Categories.Single(c => c.Id == 1).Selection, Is.EqualTo("include"));

        // AND mode
        var andVm = await service.GetIndexViewModelAsync(null, ["include:1", "include:2"], "AND");
        Assert.That(andVm.CategoryMatchMode, Is.EqualTo("and"));
        Assert.That(andVm.Stores, Has.Count.EqualTo(1));
        Assert.That(andVm.Stores[0].Id, Is.EqualTo("s1"));

        // Exclude mode
        var excludeVm = await service.GetIndexViewModelAsync(null, ["include:2", "exclude:3"], "or");
        Assert.That(excludeVm.Stores, Has.Count.EqualTo(1));
        Assert.That(excludeVm.Stores[0].Id, Is.EqualTo("s1"));
    }

    [Test]
    public async Task GetIndexViewModelAsync_SortsByNameRatingAndStall()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "c1", "c2", "s1", "s2", "s3");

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
        Assert.That(byName.SortBy, Is.EqualTo("name"));
        Assert.That(byName.Stores.Select(s => s.Name).ToArray(), Is.EqualTo(new[] { "Alpha", "Beta", "Gamma" }));

        var byRating = await service.GetIndexViewModelAsync(null, [], null, "rating");
        Assert.That(byRating.SortBy, Is.EqualTo("rating"));
        Assert.That(byRating.Stores.Select(s => s.Name).ToArray(), Is.EqualTo(new[] { "Beta", "Alpha", "Gamma" }));

        var byStall = await service.GetIndexViewModelAsync(null, [], null, "stall");
        Assert.That(byStall.SortBy, Is.EqualTo("stall"));
        Assert.That(byStall.Stores.Select(s => s.Name).ToArray(), Is.EqualTo(new[] { "Beta", "Alpha", "Gamma" }));
    }

    [Test]
    public async Task GetIndexViewModelAsync_ComputesPriceRangeFromAvailableItemsAndActiveCoverImage()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        var cover = new FileMetadata
        {
            BlobName = "cover.jpg",
            ContentType = "image/webp",
            SizeBytes = 1024,
            Status = StoredFileStatus.Active,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };
        var store = CreateStore("s1", "Meal Box");
        store.CoverImageFile = cover;
        store.Items.Add(new Item { Name = "Budget", Price = 50m, IsAvailable = true });
        store.Items.Add(new Item { Name = "Premium", Price = 120m, IsAvailable = true });
        store.Items.Add(new Item { Name = "Sold Out", Price = 10m, IsAvailable = false });

        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var vm = await service.GetIndexViewModelAsync(null, [], null);
        Assert.That(vm.Stores, Has.Count.EqualTo(1));
        var result = vm.Stores[0];

        Assert.That(result.MinPrice, Is.EqualTo(50m));
        Assert.That(result.MaxPrice, Is.EqualTo(120m));
        Assert.That(result.CoverImageUrl, Is.EqualTo("https://example.test/cover.jpg"));
    }

    [Test]
    public async Task GetStoreDetailsAsync_ReturnsNullForMissingOrUnapprovedStore()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(CreateStore("s1", "Pending", StoreApprovalStatus.Pending));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.That(await service.GetStoreDetailsAsync("missing", null), Is.Null);
        Assert.That(await service.GetStoreDetailsAsync("s1", null), Is.Null);
    }

    [Test]
    public async Task GetStoreDetailsAsync_FiltersUnavailableItemsAndPopulatesMyRating()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "c1", "c2", "s1");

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

        Assert.That(details, Is.Not.Null);
        Assert.That(details!.Items, Has.Count.EqualTo(1));
        Assert.That(details.Items[0].Name, Is.EqualTo("Adobo"));
        Assert.That(details.AverageRating, Is.EqualTo(4.0));
        Assert.That(details.RatingCount, Is.EqualTo(2));
        Assert.That(details.MyRating, Is.Not.Null);
        Assert.That(details.MyRating!.Score, Is.EqualTo(5));
        Assert.That(details.MyRating.Comment, Is.EqualTo("Great!"));
        Assert.That(details.Ratings[0].CustomerName, Is.EqualTo("Bob"));
    }

    [Test]
    public async Task SaveRatingAsync_ReturnsStoreNotFound_WhenMissingOrUnapproved()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1", "c1");

        context.Stores.Add(CreateStore("s1", "Pending", StoreApprovalStatus.Pending));
        context.Customers.Add(CreateCustomer("c1"));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.That(await service.SaveRatingAsync("missing", "c1", 5, "hi"), Is.EqualTo(RatingSaveResult.StoreNotFound));
        Assert.That(await service.SaveRatingAsync("s1", "c1", 5, "hi"), Is.EqualTo(RatingSaveResult.StoreNotFound));
    }

    [Test]
    public async Task SaveRatingAsync_ReturnsCustomerNotFound_WhenCustomerMissing()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(CreateStore("s1", "Approved"));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.That(await service.SaveRatingAsync("s1", "missing", 4, "good"), Is.EqualTo(RatingSaveResult.CustomerNotFound));
    }

    [Test]
    public async Task SaveRatingAsync_CreatesAndUpdatesRating_WithCommentNormalization()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1", "c1");

        context.Stores.Add(CreateStore("s1", "Approved"));
        context.Customers.Add(CreateCustomer("c1"));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var firstSave = await service.SaveRatingAsync("s1", "c1", 4, "   Solid meal   ");
        Assert.That(firstSave, Is.EqualTo(RatingSaveResult.Saved));

        var rating = await context.StoreRatings.SingleAsync();
        Assert.That(rating.Score, Is.EqualTo(4));
        Assert.That(rating.Comment, Is.EqualTo("Solid meal"));
        Assert.That(rating.UpdatedAt, Is.Null);

        var secondSave = await service.SaveRatingAsync("s1", "c1", 5, "   ");
        Assert.That(secondSave, Is.EqualTo(RatingSaveResult.Saved));

        var updated = await context.StoreRatings.SingleAsync();
        Assert.That(updated.Score, Is.EqualTo(5));
        Assert.That(updated.Comment, Is.Null);
        Assert.That(updated.UpdatedAt, Is.Not.Null);
    }
}