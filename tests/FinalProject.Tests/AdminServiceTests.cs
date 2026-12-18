using Microsoft.EntityFrameworkCore;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Services;
using FinalProject.Tests.Support;

namespace FinalProject.Tests;

[TestFixture]
public class AdminServiceTests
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

    [Test]
    public async Task GetPendingStoresAsync_ReturnsOnlyPendingStoresOrderedByName()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "s1", "s2", "s3", "s4", "s5");

        context.Stores.AddRange(
            new Store { AccountId = "s1", Name = "Zeta Stall", ApprovalStatus = StoreApprovalStatus.Pending },
            new Store { AccountId = "s2", Name = "Alpha Stall", ApprovalStatus = StoreApprovalStatus.Pending },
            new Store { AccountId = "s3", Name = "Approved Stall", ApprovalStatus = StoreApprovalStatus.Approved },
            new Store { AccountId = "s4", Name = "Rejected Stall", ApprovalStatus = StoreApprovalStatus.Rejected },
            new Store { AccountId = "s5", Name = "Suspended Stall", ApprovalStatus = StoreApprovalStatus.Suspended });
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var result = await service.GetPendingStoresAsync();

        Assert.That(result.Select(s => s.Name).ToArray(), Is.EqualTo(new[] { "Alpha Stall", "Zeta Stall" }));
    }

    [Test]
    public async Task ApproveStoreAsync_ApprovesPendingStoreAndRecordsReview()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "store-one", "admin-one");

        var store = new Store
        {
            AccountId = "store-one",
            Name = "One",
            ApprovalStatus = StoreApprovalStatus.Pending,
            RejectionReason = "Old reason"
        };
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var result = await service.ApproveStoreAsync(store.AccountId, "admin-one");

        Assert.That(result, Is.EqualTo(AdminOperationResult.Succeeded));
        Assert.That(store.ApprovalStatus, Is.EqualTo(StoreApprovalStatus.Approved));
        Assert.That(store.RejectionReason, Is.Null);
        Assert.That(store.ReviewedByAccountId, Is.EqualTo("admin-one"));
        Assert.That(store.ReviewedAt, Is.Not.Null);

        var review = await context.StoreReviews.SingleAsync();
        Assert.That(review.StoreId, Is.EqualTo(store.AccountId));
        Assert.That(review.AdminAccountId, Is.EqualTo("admin-one"));
        Assert.That(review.Action, Is.EqualTo(StoreReviewAction.Approved));
    }

    [Test]
    public async Task ApproveStoreAsync_ReturnsNotFoundForMissingStore()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var service = new AdminService(context);

        var result = await service.ApproveStoreAsync("missing", "admin-one");

        Assert.That(result, Is.EqualTo(AdminOperationResult.NotFound));
    }

    [Test]
    public async Task ApproveStoreAsync_RejectsStoreThatIsNotPending()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "store-one", "admin-one");

        var store = new Store
        {
            AccountId = "store-one",
            Name = "One",
            ApprovalStatus = StoreApprovalStatus.Approved
        };
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var result = await service.ApproveStoreAsync(store.AccountId, "admin-one");

        Assert.That(result, Is.EqualTo(AdminOperationResult.StoreNotPending));
        Assert.That(await context.StoreReviews.ToListAsync(), Is.Empty);
    }

    [Test]
    public async Task RejectStoreAsync_RequiresReasonAndRejectsTooLongReason()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "store-one", "admin-one");

        var store = new Store
        {
            AccountId = "store-one",
            Name = "One",
            ApprovalStatus = StoreApprovalStatus.Pending
        };
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var missingReason = await service.RejectStoreAsync(store.AccountId, "   ", "admin-one");
        var longReason = await service.RejectStoreAsync(store.AccountId, new string('a', 1001), "admin-one");

        Assert.That(missingReason, Is.EqualTo(AdminOperationResult.RejectionReasonRequired));
        Assert.That(longReason, Is.EqualTo(AdminOperationResult.ReasonTooLong));
        Assert.That(store.ApprovalStatus, Is.EqualTo(StoreApprovalStatus.Pending));
        Assert.That(await context.StoreReviews.ToListAsync(), Is.Empty);
    }

    [Test]
    public async Task RejectStoreAsync_RejectsPendingStoreWithTrimmedReason()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "store-one", "admin-one");

        var store = new Store
        {
            AccountId = "store-one",
            Name = "One",
            ApprovalStatus = StoreApprovalStatus.Pending
        };
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var result = await service.RejectStoreAsync(store.AccountId, "  Missing permits  ", "admin-one");

        Assert.That(result, Is.EqualTo(AdminOperationResult.Succeeded));
        Assert.That(store.ApprovalStatus, Is.EqualTo(StoreApprovalStatus.Rejected));
        Assert.That(store.RejectionReason, Is.EqualTo("Missing permits"));

        var review = await context.StoreReviews.SingleAsync();
        Assert.That(review.Action, Is.EqualTo(StoreReviewAction.Rejected));
        Assert.That(review.Reason, Is.EqualTo("Missing permits"));
    }

    [Test]
    public async Task SuspendStoreAsync_SuspendsApprovedStoreAndRecordsReview()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "store-one", "admin-one");

        var store = new Store
        {
            AccountId = "store-one",
            Name = "One",
            ApprovalStatus = StoreApprovalStatus.Approved
        };
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var result = await service.SuspendStoreAsync(store.AccountId, "  Health check  ", "admin-one");

        Assert.That(result, Is.EqualTo(AdminOperationResult.Succeeded));
        Assert.That(store.ApprovalStatus, Is.EqualTo(StoreApprovalStatus.Suspended));
        Assert.That(store.RejectionReason, Is.Null);
        Assert.That(store.ReviewedByAccountId, Is.EqualTo("admin-one"));
        Assert.That(store.ReviewedAt, Is.Not.Null);

        var review = await context.StoreReviews.SingleAsync();
        Assert.That(review.Action, Is.EqualTo(StoreReviewAction.Suspended));
        Assert.That(review.Reason, Is.EqualTo("Health check"));
    }

    [Test]
    public async Task SuspendStoreAsync_RejectsStoreThatIsNotApprovedOrReasonTooLong()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "pending", "approved", "admin-one");

        var pending = new Store { AccountId = "pending", Name = "Pending", ApprovalStatus = StoreApprovalStatus.Pending };
        var approved = new Store { AccountId = "approved", Name = "Approved", ApprovalStatus = StoreApprovalStatus.Approved };
        context.Stores.AddRange(pending, approved);
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var notApproved = await service.SuspendStoreAsync(pending.AccountId, "Reason", "admin-one");
        var tooLong = await service.SuspendStoreAsync(approved.AccountId, new string('x', 1001), "admin-one");

        Assert.That(notApproved, Is.EqualTo(AdminOperationResult.StoreNotApproved));
        Assert.That(tooLong, Is.EqualTo(AdminOperationResult.ReasonTooLong));
        Assert.That(approved.ApprovalStatus, Is.EqualTo(StoreApprovalStatus.Approved));
        Assert.That(await context.StoreReviews.ToListAsync(), Is.Empty);
    }

    [Test]
    public async Task ReapproveStoreAsync_ApprovesSuspendedStoreAndRecordsReview()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "store-one", "admin-one");

        var store = new Store
        {
            AccountId = "store-one",
            Name = "One",
            ApprovalStatus = StoreApprovalStatus.Suspended
        };
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var result = await service.ReapproveStoreAsync(
            store.AccountId,
            "admin-one");

        Assert.That(result, Is.EqualTo(AdminOperationResult.Succeeded));
        Assert.That(store.ApprovalStatus, Is.EqualTo(StoreApprovalStatus.Approved));
        Assert.That(store.ReviewedByAccountId, Is.EqualTo("admin-one"));
        Assert.That(store.ReviewedAt, Is.Not.Null);

        var review = await context.StoreReviews.SingleAsync();
        Assert.That(review.StoreId, Is.EqualTo(store.AccountId));
        Assert.That(review.AdminAccountId, Is.EqualTo("admin-one"));
        Assert.That(review.Action, Is.EqualTo(StoreReviewAction.Approved));
    }

    [Test]
    public async Task ReapproveStoreAsync_RejectsStoresThatAreNotSuspended()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        await SeedAccountsAsync(context, "store-one", "admin-one");

        var store = new Store
        {
            AccountId = "store-one",
            Name = "One",
            ApprovalStatus = StoreApprovalStatus.Approved
        };
        context.Stores.Add(store);
        await context.SaveChangesAsync();

        var service = new AdminService(context);

        var result = await service.ReapproveStoreAsync(
            store.AccountId,
            "admin-one");

        Assert.That(result, Is.EqualTo(AdminOperationResult.StoreNotSuspended));
        Assert.That(store.ApprovalStatus, Is.EqualTo(StoreApprovalStatus.Approved));
        Assert.That(await context.StoreReviews.ToListAsync(), Is.Empty);
    }

    [Test]
    public async Task CategoryCrud_PreventsDuplicatesAndHandlesNotFound()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var service = new AdminService(context);

        var create1 = await service.CreateCategoryAsync("  Rice Meals  ");
        var duplicate = await service.CreateCategoryAsync("Rice Meals");
        var create2 = await service.CreateCategoryAsync("Drinks");

        Assert.That(create1, Is.EqualTo(AdminOperationResult.Succeeded));
        Assert.That(duplicate, Is.EqualTo(AdminOperationResult.DuplicateCategoryName));
        Assert.That(create2, Is.EqualTo(AdminOperationResult.Succeeded));

        var categories = await service.GetCategoriesAsync();
        var riceMealsMatches = categories.Where(c => c.Name == "Rice Meals").ToList();
        Assert.That(riceMealsMatches, Has.Count.EqualTo(1));
        var riceMeals = riceMealsMatches[0];

        var editMissing = await service.EditCategoryAsync(999, "Snacks");
        var editDuplicate = await service.EditCategoryAsync(riceMeals.Id, "Drinks");
        var editOk = await service.EditCategoryAsync(riceMeals.Id, "  Silog Meals ");

        Assert.That(editMissing, Is.EqualTo(AdminOperationResult.NotFound));
        Assert.That(editDuplicate, Is.EqualTo(AdminOperationResult.DuplicateCategoryName));
        Assert.That(editOk, Is.EqualTo(AdminOperationResult.Succeeded));

        var deleteMissing = await service.DeleteCategoryAsync(999);
        var deleteOk = await service.DeleteCategoryAsync(riceMeals.Id);

        Assert.That(deleteMissing, Is.EqualTo(AdminOperationResult.NotFound));
        Assert.That(deleteOk, Is.EqualTo(AdminOperationResult.Succeeded));
        Assert.That(await context.Categories.ToListAsync(), Has.Count.EqualTo(1));
    }
}