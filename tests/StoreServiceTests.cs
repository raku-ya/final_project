using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Services;
using FinalProject.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace FinalProject.Tests;

public class StoreServiceTests
{
    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"StoreServiceTests_{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new ApplicationDbContext(options);
    }

    private static StoreService CreateService(ApplicationDbContext context, IFileStorage? fileStorage = null)
        => new(context, fileStorage ?? new FakeFileStorage());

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

    [Fact]
    public async Task GetIndexViewModelAsync_ReturnsNull_WhenStoreMissing()
    {
        await using var context = CreateDbContext();
        var service = CreateService(context);

        Assert.Null(await service.GetIndexViewModelAsync("missing"));
    }

    [Fact]
    public async Task GetIndexViewModelAsync_ReturnsUrlsCategoriesAndAllSevenDays()
    {
        await using var context = CreateDbContext();
        context.Categories.AddRange(
            new Category { Id = 1, Name = "Silog" },
            new Category { Id = 2, Name = "Drinks" });

        var activeCover = new FileMetadata { BlobName = "cover.jpg", Status = StoredFileStatus.Active };
        var activeItemImg = new FileMetadata { BlobName = "item-active.jpg", Status = StoredFileStatus.Active };
        var pendingItemImg = new FileMetadata { BlobName = "item-del.jpg", Status = StoredFileStatus.PendingDeletion };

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

        Assert.NotNull(vm);
        Assert.Equal("https://example.test/files/cover.jpg", vm!.CoverImageUrl);
        Assert.Single(vm.ItemImageUrls);
        Assert.Equal("https://example.test/files/item-active.jpg", vm.ItemImageUrls[10]);
        Assert.Equal(["Drinks", "Silog"], vm.AvailableCategories.Select(c => c.Name).ToArray());
        Assert.Equal([2], vm.SelectedCategoryIds);
        Assert.Equal(7, vm.Hours.Count);
        Assert.False(vm.Hours.Single(h => h.DayOfWeek == DayOfWeek.Monday).IsClosed);
        Assert.True(vm.Hours.Single(h => h.DayOfWeek == DayOfWeek.Sunday).IsClosed);
    }

    [Fact]
    public async Task GetProfileViewModelAsync_ReturnsNullWhenMissing_AndActiveCoverOnly()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(new Store
        {
            AccountId = "s1",
            Name = "Test Stall",
            Description = "Desc",
            StallNumber = 4,
            CoverImageFile = new FileMetadata { BlobName = "inactive.jpg", Status = StoredFileStatus.PendingDeletion }
        });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.Null(await service.GetProfileViewModelAsync("missing"));

        var profile = await service.GetProfileViewModelAsync("s1");
        Assert.NotNull(profile);
        Assert.Equal("Test Stall", profile!.Name);
        Assert.Equal("Desc", profile.Description);
        Assert.Equal(4, profile.StallNumber);
        Assert.Null(profile.CoverImageUrl);
    }

    [Fact]
    public async Task GetRegistrationStatusAsync_ReturnsStoreOrNull()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(new Store { AccountId = "s1", Name = "My Store" });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.NotNull(await service.GetRegistrationStatusAsync("s1"));
        Assert.Null(await service.GetRegistrationStatusAsync("missing"));
    }

    [Fact]
    public async Task UpdateProfileAsync_HandlesNotFoundAndTrimsFields()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(new Store { AccountId = "s1", Name = "Old Name" });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var missing = await service.UpdateProfileAsync("missing", new StoreProfileViewModel { Name = "X" });
        Assert.Equal(StoreOperationStatus.NotFound, missing.Status);

        var result = await service.UpdateProfileAsync("s1", new StoreProfileViewModel
        {
            Name = "  New Name  ",
            Description = "  Fresh food  ",
            StallNumber = 7
        });

        Assert.Equal(StoreOperationStatus.Succeeded, result.Status);
        var updated = await context.Stores.SingleAsync(s => s.AccountId == "s1");
        Assert.Equal("New Name", updated.Name);
        Assert.Equal("Fresh food", updated.Description);
        Assert.Equal(7, updated.StallNumber);
    }

    [Fact]
    public async Task CreateItemAsync_HandlesNotFoundAndSavesTrimmedItem()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var missing = await service.CreateItemAsync("missing", new StoreItemViewModel { Name = "Burger", Price = 50m });
        Assert.Equal(StoreOperationStatus.NotFound, missing.Status);

        var created = await service.CreateItemAsync("s1", new StoreItemViewModel
        {
            Name = "  Adobo  ",
            Description = "  Savory  ",
            Price = 75m,
            IsAvailable = true
        });

        Assert.Equal(StoreOperationStatus.Succeeded, created.Status);
        var item = await context.Items.SingleAsync();
        Assert.Equal("s1", item.StoreId);
        Assert.Equal("Adobo", item.Name);
        Assert.Equal("Savory", item.Description);
        Assert.Equal(75m, item.Price);
        Assert.True(item.IsAvailable);
    }

    [Fact]
    public async Task EditItemAsync_EnforcesStoreOwnershipAndUpdatesFields()
    {
        await using var context = CreateDbContext();
        context.Stores.AddRange(
            new Store { AccountId = "s1", Name = "Owner" },
            new Store { AccountId = "s2", Name = "Other" });
        var item = new Item { StoreId = "s1", Name = "Old", Price = 40m, IsAvailable = true };
        context.Items.Add(item);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var wrongOwner = await service.EditItemAsync("s2", item.Id, new StoreItemViewModel { Name = "Hack", Price = 1m });
        Assert.Equal(StoreOperationStatus.NotFound, wrongOwner.Status);

        var ok = await service.EditItemAsync("s1", item.Id, new StoreItemViewModel
        {
            Name = "  Updated  ",
            Description = "  New desc  ",
            Price = 55m,
            IsAvailable = false
        });

        Assert.Equal(StoreOperationStatus.Succeeded, ok.Status);
        var refreshed = await context.Items.SingleAsync(i => i.Id == item.Id);
        Assert.Equal("Updated", refreshed.Name);
        Assert.Equal("New desc", refreshed.Description);
        Assert.Equal(55m, refreshed.Price);
        Assert.False(refreshed.IsAvailable);
    }

    [Fact]
    public async Task DeleteItemAsync_EnforcesOwnership_MarksImagePendingDeletion_AndRemovesItem()
    {
        await using var context = CreateDbContext();
        var image = new FileMetadata { BlobName = "dish.jpg", Status = StoredFileStatus.Active };
        var item = new Item { StoreId = "s1", Name = "Tapa", Price = 80m, ImageFile = image };
        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        context.Items.Add(item);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var wrongOwner = await service.DeleteItemAsync("s2", item.Id);
        Assert.Equal(StoreOperationStatus.NotFound, wrongOwner.Status);

        var deleted = await service.DeleteItemAsync("s1", item.Id);
        Assert.Equal(StoreOperationStatus.Succeeded, deleted.Status);
        Assert.Empty(await context.Items.ToListAsync());
        Assert.Equal(StoredFileStatus.PendingDeletion, image.Status);
    }

    [Fact]
    public async Task ToggleItemAvailabilityAsync_EnforcesOwnershipAndTogglesState()
    {
        await using var context = CreateDbContext();
        var item = new Item { StoreId = "s1", Name = "Sisig", Price = 90m, IsAvailable = true };
        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        context.Items.Add(item);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var wrongOwner = await service.ToggleItemAvailabilityAsync("other", item.Id);
        Assert.Equal(StoreOperationStatus.NotFound, wrongOwner.Status);

        var first = await service.ToggleItemAvailabilityAsync("s1", item.Id);
        Assert.Equal(StoreOperationStatus.Succeeded, first.Status);
        Assert.False((await context.Items.SingleAsync()).IsAvailable);

        var second = await service.ToggleItemAvailabilityAsync("s1", item.Id);
        Assert.Equal(StoreOperationStatus.Succeeded, second.Status);
        Assert.True((await context.Items.SingleAsync()).IsAvailable);
    }

    [Fact]
    public async Task UpdateCategoriesAsync_ValidatesStoreAndCategoryIds_AndDeduplicates()
    {
        await using var context = CreateDbContext();
        context.Categories.AddRange(
            new Category { Id = 1, Name = "Silog" },
            new Category { Id = 2, Name = "Drinks" });
        var store = new Store { AccountId = "s1", Name = "Stall" };
        store.StoreCategories.Add(new StoreCategory { StoreId = "s1", CategoryId = 1 });
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.Equal(
            StoreOperationStatus.NotFound,
            (await service.UpdateCategoriesAsync("missing", [1])).Status);

        Assert.Equal(
            StoreOperationStatus.InvalidCategories,
            (await service.UpdateCategoriesAsync("s1", [1, 999])).Status);

        var updated = await service.UpdateCategoriesAsync("s1", [2, 2]);
        Assert.Equal(StoreOperationStatus.Succeeded, updated.Status);

        var ids = await context.StoreCategories
            .Where(sc => sc.StoreId == "s1")
            .Select(sc => sc.CategoryId)
            .ToListAsync();
        Assert.Equal([2], ids);
    }

    [Fact]
    public async Task UpdateHoursAsync_ValidatesStructureTimesAndStore()
    {
        await using var context = CreateDbContext();
        context.Stores.Add(new Store { AccountId = "s1", Name = "Stall" });
        await context.SaveChangesAsync();

        var service = CreateService(context);

        Assert.Equal(StoreOperationStatus.InvalidHours, (await service.UpdateHoursAsync("s1", null)).Status);
        Assert.Equal(StoreOperationStatus.InvalidHours, (await service.UpdateHoursAsync("s1", [])).Status);

        var duplicateDay = BuildFullWeekHours();
        duplicateDay[0].DayOfWeek = DayOfWeek.Monday;
        Assert.Equal(StoreOperationStatus.InvalidHours, (await service.UpdateHoursAsync("s1", duplicateDay)).Status);

        var badTime = BuildFullWeekHours();
        var tuesday = badTime.Single(h => h.DayOfWeek == DayOfWeek.Tuesday);
        tuesday.IsClosed = false;
        tuesday.OpenTime = new TimeOnly(17, 0);
        tuesday.CloseTime = new TimeOnly(8, 0);
        var badTimeResult = await service.UpdateHoursAsync("s1", badTime);
        Assert.Equal(StoreOperationStatus.InvalidHour, badTimeResult.Status);

        Assert.Equal(
            StoreOperationStatus.NotFound,
            (await service.UpdateHoursAsync("missing", BuildFullWeekHours())).Status);
    }

    [Fact]
    public async Task UpdateHoursAsync_CreatesUpdatesAndClearsTimesWhenClosed()
    {
        await using var context = CreateDbContext();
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
        Assert.Equal(StoreOperationStatus.Succeeded, result.Status);

        var saved = await context.StoreHours.Where(h => h.StoreId == "s1").ToListAsync();
        Assert.Equal(7, saved.Count);

        var savedMon = saved.Single(h => h.DayOfWeek == DayOfWeek.Monday);
        Assert.True(savedMon.IsClosed);
        Assert.Null(savedMon.OpenTime);
        Assert.Null(savedMon.CloseTime);

        var savedWed = saved.Single(h => h.DayOfWeek == DayOfWeek.Wednesday);
        Assert.False(savedWed.IsClosed);
        Assert.Equal(new TimeOnly(10, 0), savedWed.OpenTime);
        Assert.Equal(new TimeOnly(20, 0), savedWed.CloseTime);
    }
}