using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Services;
using FinalProject.Tests.Support;
using FinalProject.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace FinalProject.Tests;

[TestFixture]
public class StoreServiceTests
{
    private static StoreService CreateService(ApplicationDbContext context, IFileStorage? fileStorage = null)
        => new(context, fileStorage ?? new FakeFileStorage());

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

    private static List<StoreHourViewModel> BuildFullWeekHours(
        bool isClosed = true,
        TimeOnly? open = null,
        TimeOnly? close = null)
    {
        return Enum.GetValues<DayOfWeek>()
            .Select(day => new StoreHourViewModel
            {
                DayOfWeek = day,
                IsClosed = isClosed,
                OpenTime = open,
                CloseTime = close
            })
            .ToList();
    }

    [Test]
    public async Task GetIndexViewModelAsync_ReturnsNull_WhenStoreMissing()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var service = CreateService(context);

        Assert.That(await service.GetIndexViewModelAsync("missing"), Is.Null);
    }

    [Test]
    public async Task GetIndexViewModelAsync_ReturnsUrlsCategoriesAndAllSevenDays()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Categories.AddRange(
            new Category { Id = 1, Name = "Silog" },
            new Category { Id = 2, Name = "Drinks" });

        var activeCover = new FileMetadata
        {
            BlobName = "cover.jpg",
            ContentType = "image/webp",
            SizeBytes = 1024,
            Status = StoredFileStatus.Active,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };
        var activeItemImg = new FileMetadata
        {
            BlobName = "item-active.jpg",
            ContentType = "image/webp",
            SizeBytes = 1024,
            Status = StoredFileStatus.Active,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };
        var pendingItemImg = new FileMetadata
        {
            BlobName = "item-del.jpg",
            ContentType = "image/webp",
            SizeBytes = 1024,
            Status = StoredFileStatus.PendingDeletion,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };

        var store = new Store
        {
            AccountId = "s1",
            Name = "Lagoon Grill",
            CoverImageFile = activeCover
        };
        store.StoreCategories.Add(new StoreCategory { StoreId = "s1", CategoryId = 2 });
        store.Items.Add(new Item { Id = 10, StoreId = "s1", Name = "Active", Price = 50m, ImageFile = activeItemImg });
        store.Items.Add(new Item { Id = 11, StoreId = "s1", Name = "Old", Price = 60m, ImageFile = pendingItemImg });

        context.Stores.Add(store);
        context.StoreHours.Add(new StoreHour
        {
            StoreId = "s1",
            DayOfWeek = DayOfWeek.Monday,
            IsClosed = false,
            OpenTime = new TimeOnly(8, 0),
            CloseTime = new TimeOnly(17, 0)
        });
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var vm = await service.GetIndexViewModelAsync("s1");

        Assert.That(vm, Is.Not.Null);
        Assert.That(vm!.CoverImageUrl, Is.EqualTo("https://example.test/cover.jpg"));
        Assert.That(vm.ItemImageUrls, Has.Count.EqualTo(1));
        Assert.That(vm.ItemImageUrls[10], Is.EqualTo("https://example.test/item-active.jpg"));
        Assert.That(vm.AvailableCategories.Select(c => c.Name).ToArray(), Is.EqualTo(new[] { "Drinks", "Silog" }));
        Assert.That(vm.SelectedCategoryIds, Is.EqualTo(new[] { 2 }));
        Assert.That(vm.Hours, Has.Count.EqualTo(7));
        Assert.That(vm.Hours.Single(h => h.DayOfWeek == DayOfWeek.Monday).IsClosed, Is.False);
        Assert.That(vm.Hours.Single(h => h.DayOfWeek == DayOfWeek.Sunday).IsClosed, Is.True);
    }

    [Test]
    public async Task GetProfileViewModelAsync_ReturnsNullWhenMissing_AndActiveCoverOnly()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(new Store
        {
            AccountId = "s1",
            Name = "Test Stall",
            Description = "Desc",
            StallNumber = 4,
            CoverImageFile = new FileMetadata
            {
                BlobName = "inactive.jpg",
                ContentType = "image/webp",
                SizeBytes = 1024,
                Status = StoredFileStatus.PendingDeletion,
                OwnerStoreAccountId = "s1",
                CreatedAtUtc = DateTime.UtcNow
            }
        });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.That(await service.GetProfileViewModelAsync("missing"), Is.Null);

        var profile = await service.GetProfileViewModelAsync("s1");
        Assert.That(profile, Is.Not.Null);
        Assert.That(profile!.Name, Is.EqualTo("Test Stall"));
        Assert.That(profile.Description, Is.EqualTo("Desc"));
        Assert.That(profile.StallNumber, Is.EqualTo(4));
        Assert.That(profile.CoverImageUrl, Is.Null);
    }

    [Test]
    public async Task GetRegistrationStatusAsync_ReturnsStoreOrNull()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(new Store { AccountId = "s1", Name = "My Store" });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.That(await service.GetRegistrationStatusAsync("s1"), Is.Not.Null);
        Assert.That(await service.GetRegistrationStatusAsync("missing"), Is.Null);
    }

    [Test]
    public async Task UpdateProfileAsync_HandlesNotFoundAndTrimsFields()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(new Store { AccountId = "s1", Name = "Old Name" });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var missing = await service.UpdateProfileAsync("missing", new StoreProfileViewModel { Name = "X" });
        Assert.That(missing.Status, Is.EqualTo(StoreOperationStatus.NotFound));

        var result = await service.UpdateProfileAsync("s1", new StoreProfileViewModel
        {
            Name = "  New Name  ",
            Description = "  Fresh food  ",
            StallNumber = 7
        });

        Assert.That(result.Status, Is.EqualTo(StoreOperationStatus.Succeeded));
        var updated = await context.Stores.SingleAsync(s => s.AccountId == "s1");
        Assert.That(updated.Name, Is.EqualTo("New Name"));
        Assert.That(updated.Description, Is.EqualTo("Fresh food"));
        Assert.That(updated.StallNumber, Is.EqualTo(7));
    }

    [Test]
    public async Task CreateItemAsync_HandlesNotFoundAndSavesTrimmedItem()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var missing = await service.CreateItemAsync("missing", new StoreItemViewModel { Name = "Burger", Price = 50m });
        Assert.That(missing.Status, Is.EqualTo(StoreOperationStatus.NotFound));

        var created = await service.CreateItemAsync("s1", new StoreItemViewModel
        {
            Name = "  Adobo  ",
            Description = "  Savory  ",
            Price = 75m,
            IsAvailable = true
        });

        Assert.That(created.Status, Is.EqualTo(StoreOperationStatus.Succeeded));
        var item = await context.Items.SingleAsync();
        Assert.That(item.StoreId, Is.EqualTo("s1"));
        Assert.That(item.Name, Is.EqualTo("Adobo"));
        Assert.That(item.Description, Is.EqualTo("Savory"));
        Assert.That(item.Price, Is.EqualTo(75m));
        Assert.That(item.IsAvailable, Is.True);
    }

    [Test]
    public async Task EditItemAsync_EnforcesStoreOwnershipAndUpdatesFields()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1", "s2");

        context.Stores.AddRange(
            new Store { AccountId = "s1", Name = "Owner" },
            new Store { AccountId = "s2", Name = "Other" });
        var item = new Item { StoreId = "s1", Name = "Old", Price = 40m, IsAvailable = true };
        context.Items.Add(item);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var wrongOwner = await service.EditItemAsync("s2", item.Id, new StoreItemViewModel { Name = "Hack", Price = 1m });
        Assert.That(wrongOwner.Status, Is.EqualTo(StoreOperationStatus.NotFound));

        var ok = await service.EditItemAsync("s1", item.Id, new StoreItemViewModel
        {
            Name = "  Updated  ",
            Description = "  New desc  ",
            Price = 55m,
            IsAvailable = false
        });

        Assert.That(ok.Status, Is.EqualTo(StoreOperationStatus.Succeeded));
        var refreshed = await context.Items.SingleAsync(i => i.Id == item.Id);
        Assert.That(refreshed.Name, Is.EqualTo("Updated"));
        Assert.That(refreshed.Description, Is.EqualTo("New desc"));
        Assert.That(refreshed.Price, Is.EqualTo(55m));
        Assert.That(refreshed.IsAvailable, Is.False);
    }

    [Test]
    public async Task DeleteItemAsync_EnforcesOwnership_MarksImagePendingDeletion_AndRemovesItem()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        var image = new FileMetadata
        {
            BlobName = "dish.jpg",
            ContentType = "image/webp",
            SizeBytes = 1024,
            Status = StoredFileStatus.Active,
            OwnerStoreAccountId = "s1",
            CreatedAtUtc = DateTime.UtcNow
        };
        var item = new Item { StoreId = "s1", Name = "Tapa", Price = 80m, ImageFile = image };
        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        context.Items.Add(item);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var wrongOwner = await service.DeleteItemAsync("s2", item.Id);
        Assert.That(wrongOwner.Status, Is.EqualTo(StoreOperationStatus.NotFound));

        var deleted = await service.DeleteItemAsync("s1", item.Id);
        Assert.That(deleted.Status, Is.EqualTo(StoreOperationStatus.Succeeded));
        Assert.That(await context.Items.ToListAsync(), Is.Empty);
        Assert.That(image.Status, Is.EqualTo(StoredFileStatus.PendingDeletion));
    }

    [Test]
    public async Task ToggleItemAvailabilityAsync_EnforcesOwnershipAndTogglesState()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        var item = new Item { StoreId = "s1", Name = "Sisig", Price = 90m, IsAvailable = true };
        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        context.Items.Add(item);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var wrongOwner = await service.ToggleItemAvailabilityAsync("other", item.Id);
        Assert.That(wrongOwner.Status, Is.EqualTo(StoreOperationStatus.NotFound));

        var first = await service.ToggleItemAvailabilityAsync("s1", item.Id);
        Assert.That(first.Status, Is.EqualTo(StoreOperationStatus.Succeeded));
        Assert.That((await context.Items.SingleAsync()).IsAvailable, Is.False);

        var second = await service.ToggleItemAvailabilityAsync("s1", item.Id);
        Assert.That(second.Status, Is.EqualTo(StoreOperationStatus.Succeeded));
        Assert.That((await context.Items.SingleAsync()).IsAvailable, Is.True);
    }

    [Test]
    public async Task UpdateCategoriesAsync_ValidatesStoreAndCategoryIds_AndDeduplicates()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Categories.AddRange(
            new Category { Id = 1, Name = "Silog" },
            new Category { Id = 2, Name = "Drinks" });
        var store = new Store { AccountId = "s1", Name = "Stall" };
        store.StoreCategories.Add(new StoreCategory { StoreId = "s1", CategoryId = 1 });
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.That(
            (await service.UpdateCategoriesAsync("missing", [1])).Status,
            Is.EqualTo(StoreOperationStatus.NotFound));

        Assert.That(
            (await service.UpdateCategoriesAsync("s1", [1, 999])).Status,
            Is.EqualTo(StoreOperationStatus.InvalidCategories));

        var updated = await service.UpdateCategoriesAsync("s1", [2, 2]);
        Assert.That(updated.Status, Is.EqualTo(StoreOperationStatus.Succeeded));

        var ids = await context.StoreCategories
            .Where(sc => sc.StoreId == "s1")
            .Select(sc => sc.CategoryId)
            .ToListAsync();
        Assert.That(ids, Is.EqualTo(new[] { 2 }));
    }

    [Test]
    public async Task UpdateHoursAsync_ValidatesStructureTimesAndStore()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.That((await service.UpdateHoursAsync("s1", null)).Status, Is.EqualTo(StoreOperationStatus.InvalidHours));
        Assert.That((await service.UpdateHoursAsync("s1", [])).Status, Is.EqualTo(StoreOperationStatus.InvalidHours));

        var duplicateDay = BuildFullWeekHours();
        duplicateDay[0].DayOfWeek = DayOfWeek.Monday;
        Assert.That((await service.UpdateHoursAsync("s1", duplicateDay)).Status, Is.EqualTo(StoreOperationStatus.InvalidHours));

        var badTime = BuildFullWeekHours();
        var tuesday = badTime.Single(h => h.DayOfWeek == DayOfWeek.Tuesday);
        tuesday.IsClosed = false;
        tuesday.OpenTime = new TimeOnly(17, 0);
        tuesday.CloseTime = new TimeOnly(8, 0);
        var badTimeResult = await service.UpdateHoursAsync("s1", badTime);
        Assert.That(badTimeResult.Status, Is.EqualTo(StoreOperationStatus.InvalidHour));

        Assert.That(
            (await service.UpdateHoursAsync("missing", BuildFullWeekHours())).Status,
            Is.EqualTo(StoreOperationStatus.NotFound));
    }

    [Test]
    public async Task UpdateHoursAsync_CreatesUpdatesAndClearsTimesWhenClosed()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1");

        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        context.StoreHours.Add(new StoreHour
        {
            StoreId = "s1",
            DayOfWeek = DayOfWeek.Monday,
            IsClosed = false,
            OpenTime = new TimeOnly(9, 0),
            CloseTime = new TimeOnly(18, 0)
        });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var submitted = BuildFullWeekHours(isClosed: true, open: new TimeOnly(8, 0), close: new TimeOnly(17, 0));
        var wednesday = submitted.Single(h => h.DayOfWeek == DayOfWeek.Wednesday);
        wednesday.IsClosed = false;
        wednesday.OpenTime = new TimeOnly(10, 0);
        wednesday.CloseTime = new TimeOnly(20, 0);

        var result = await service.UpdateHoursAsync("s1", submitted);
        Assert.That(result.Status, Is.EqualTo(StoreOperationStatus.Succeeded));

        var saved = await context.StoreHours.Where(h => h.StoreId == "s1").ToListAsync();
        Assert.That(saved, Has.Count.EqualTo(7));

        var savedMon = saved.Single(h => h.DayOfWeek == DayOfWeek.Monday);
        Assert.That(savedMon.IsClosed, Is.True);
        Assert.That(savedMon.OpenTime, Is.Null);
        Assert.That(savedMon.CloseTime, Is.Null);

        var savedWed = saved.Single(h => h.DayOfWeek == DayOfWeek.Wednesday);
        Assert.That(savedWed.IsClosed, Is.False);
        Assert.That(savedWed.OpenTime, Is.EqualTo(new TimeOnly(10, 0)));
        Assert.That(savedWed.CloseTime, Is.EqualTo(new TimeOnly(20, 0)));
    }
}