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

        private static ApplicationDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            return new ApplicationDbContext(options);
        }
    }
}
