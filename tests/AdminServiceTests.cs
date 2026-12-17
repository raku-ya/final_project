using Microsoft.EntityFrameworkCore;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Services;
using Xunit;

namespace FinalProject.Tests
{
    public class AdminServiceTests
    {
        [Fact]
        public async Task GetPendingStoresAsync_ReturnsOnlyPendingStoresOrderedByName()
        {
            await using var context = CreateContext();
            context.Stores.AddRange(
                new Store { AccountId = "s1", Name = "Zeta Stall", ApprovalStatus = StoreApprovalStatus.Pending },
                new Store { AccountId = "s2", Name = "Alpha Stall", ApprovalStatus = StoreApprovalStatus.Pending },
                new Store { AccountId = "s3", Name = "Approved Stall", ApprovalStatus = StoreApprovalStatus.Approved },
                new Store { AccountId = "s4", Name = "Rejected Stall", ApprovalStatus = StoreApprovalStatus.Rejected },
                new Store { AccountId = "s5", Name = "Suspended Stall", ApprovalStatus = StoreApprovalStatus.Suspended });
            await context.SaveChangesAsync();

            var service = new AdminService(context);

            var result = await service.GetPendingStoresAsync();

            Assert.Equal(new[] { "Alpha Stall", "Zeta Stall" }, result.Select(s => s.Name));
        }

        [Fact]
        public async Task ApproveStoreAsync_ApprovesPendingStoreAndRecordsReview()
        {
            await using var context = CreateContext();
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

            Assert.Equal(AdminOperationResult.Succeeded, result);
            Assert.Equal(StoreApprovalStatus.Approved, store.ApprovalStatus);
            Assert.Null(store.RejectionReason);
            Assert.Equal("admin-one", store.ReviewedByAccountId);
            Assert.NotNull(store.ReviewedAt);

            var review = await context.StoreReviews.SingleAsync();
            Assert.Equal(store.AccountId, review.StoreId);
            Assert.Equal("admin-one", review.AdminAccountId);
            Assert.Equal(StoreReviewAction.Approved, review.Action);
        }

        [Fact]
        public async Task ApproveStoreAsync_ReturnsNotFoundForMissingStore()
        {
            await using var context = CreateContext();
            var service = new AdminService(context);

            var result = await service.ApproveStoreAsync("missing", "admin-one");

            Assert.Equal(AdminOperationResult.NotFound, result);
        }

        [Fact]
        public async Task ApproveStoreAsync_RejectsStoreThatIsNotPending()
        {
            await using var context = CreateContext();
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

            Assert.Equal(AdminOperationResult.StoreNotPending, result);
            Assert.Empty(await context.StoreReviews.ToListAsync());
        }

        [Fact]
        public async Task RejectStoreAsync_RequiresReasonAndRejectsTooLongReason()
        {
            await using var context = CreateContext();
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

            Assert.Equal(AdminOperationResult.RejectionReasonRequired, missingReason);
            Assert.Equal(AdminOperationResult.ReasonTooLong, longReason);
            Assert.Equal(StoreApprovalStatus.Pending, store.ApprovalStatus);
            Assert.Empty(await context.StoreReviews.ToListAsync());
        }

        [Fact]
        public async Task RejectStoreAsync_RejectsPendingStoreWithTrimmedReason()
        {
            await using var context = CreateContext();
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

            Assert.Equal(AdminOperationResult.Succeeded, result);
            Assert.Equal(StoreApprovalStatus.Rejected, store.ApprovalStatus);
            Assert.Equal("Missing permits", store.RejectionReason);

            var review = await context.StoreReviews.SingleAsync();
            Assert.Equal(StoreReviewAction.Rejected, review.Action);
            Assert.Equal("Missing permits", review.Reason);
        }

        [Fact]
        public async Task SuspendStoreAsync_SuspendsApprovedStoreAndRecordsReview()
        {
            await using var context = CreateContext();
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

            Assert.Equal(AdminOperationResult.Succeeded, result);
            Assert.Equal(StoreApprovalStatus.Suspended, store.ApprovalStatus);
            Assert.Null(store.RejectionReason);
            Assert.Equal("admin-one", store.ReviewedByAccountId);
            Assert.NotNull(store.ReviewedAt);

            var review = await context.StoreReviews.SingleAsync();
            Assert.Equal(StoreReviewAction.Suspended, review.Action);
            Assert.Equal("Health check", review.Reason);
        }

        [Fact]
        public async Task SuspendStoreAsync_RejectsStoreThatIsNotApprovedOrReasonTooLong()
        {
            await using var context = CreateContext();
            var pending = new Store { AccountId = "pending", Name = "Pending", ApprovalStatus = StoreApprovalStatus.Pending };
            var approved = new Store { AccountId = "approved", Name = "Approved", ApprovalStatus = StoreApprovalStatus.Approved };
            context.Stores.AddRange(pending, approved);
            await context.SaveChangesAsync();

            var service = new AdminService(context);

            var notApproved = await service.SuspendStoreAsync(pending.AccountId, "Reason", "admin-one");
            var tooLong = await service.SuspendStoreAsync(approved.AccountId, new string('x', 1001), "admin-one");

            Assert.Equal(AdminOperationResult.StoreNotApproved, notApproved);
            Assert.Equal(AdminOperationResult.ReasonTooLong, tooLong);
            Assert.Equal(StoreApprovalStatus.Approved, approved.ApprovalStatus);
            Assert.Empty(await context.StoreReviews.ToListAsync());
        }

        [Fact]
        public async Task ReapproveStoreAsync_ApprovesSuspendedStoreAndRecordsReview()
        {
            await using var context = CreateContext();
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

            Assert.Equal(AdminOperationResult.Succeeded, result);
            Assert.Equal(StoreApprovalStatus.Approved, store.ApprovalStatus);
            Assert.Equal("admin-one", store.ReviewedByAccountId);
            Assert.NotNull(store.ReviewedAt);

            var review = await context.StoreReviews.SingleAsync();
            Assert.Equal(store.AccountId, review.StoreId);
            Assert.Equal("admin-one", review.AdminAccountId);
            Assert.Equal(StoreReviewAction.Approved, review.Action);
        }

        [Fact]
        public async Task ReapproveStoreAsync_RejectsStoresThatAreNotSuspended()
        {
            await using var context = CreateContext();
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

            Assert.Equal(AdminOperationResult.StoreNotSuspended, result);
            Assert.Equal(StoreApprovalStatus.Approved, store.ApprovalStatus);
            Assert.Empty(await context.StoreReviews.ToListAsync());
        }

        [Fact]
        public async Task CategoryCrud_PreventsDuplicatesAndHandlesNotFound()
        {
            await using var context = CreateContext();
            var service = new AdminService(context);

            var create1 = await service.CreateCategoryAsync("  Rice Meals  ");
            var duplicate = await service.CreateCategoryAsync("Rice Meals");
            var create2 = await service.CreateCategoryAsync("Drinks");

            Assert.Equal(AdminOperationResult.Succeeded, create1);
            Assert.Equal(AdminOperationResult.DuplicateCategoryName, duplicate);
            Assert.Equal(AdminOperationResult.Succeeded, create2);

            var categories = await service.GetCategoriesAsync();
            var riceMeals = Assert.Single(categories, c => c.Name == "Rice Meals");

            var editMissing = await service.EditCategoryAsync(999, "Snacks");
            var editDuplicate = await service.EditCategoryAsync(riceMeals.Id, "Drinks");
            var editOk = await service.EditCategoryAsync(riceMeals.Id, "  Silog Meals ");

            Assert.Equal(AdminOperationResult.NotFound, editMissing);
            Assert.Equal(AdminOperationResult.DuplicateCategoryName, editDuplicate);
            Assert.Equal(AdminOperationResult.Succeeded, editOk);

            var deleteMissing = await service.DeleteCategoryAsync(999);
            var deleteOk = await service.DeleteCategoryAsync(riceMeals.Id);

            Assert.Equal(AdminOperationResult.NotFound, deleteMissing);
            Assert.Equal(AdminOperationResult.Succeeded, deleteOk);
            Assert.Single(await context.Categories.ToListAsync());
        }

        private static ApplicationDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new ApplicationDbContext(options);
        }
    }
}