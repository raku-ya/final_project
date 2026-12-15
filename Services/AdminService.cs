using Microsoft.EntityFrameworkCore;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;

namespace FinalProject.Services
{
    public class AdminService : IAdminService
    {
        private readonly ApplicationDbContext _context;

        public AdminService(ApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<Store>> GetPendingStoresAsync()
        {
            return _context.Stores
                .Where(s => s.ApprovalStatus == StoreApprovalStatus.Pending)
                .OrderBy(s => s.Name)
                .ToListAsync();
        }

        public Task<List<Store>> GetAllStoresAsync()
        {
            return _context.Stores
                .OrderBy(s => s.Name)
                .ToListAsync();
        }

        public Task<Store?> GetStoreDetailsAsync(string id)
        {
            return _context.Stores
                .Include(s => s.Reviews)
                    .ThenInclude(r => r.Admin)
                .FirstOrDefaultAsync(s => s.AccountId == id);
        }

        public async Task<AdminOperationResult> ApproveStoreAsync(
            string id,
            string adminAccountId)
        {
            var store = await _context.Stores.FindAsync(id);

            if (store == null)
                return AdminOperationResult.NotFound;

            if (store.ApprovalStatus != StoreApprovalStatus.Pending)
                return AdminOperationResult.StoreNotPending;

            store.ApprovalStatus = StoreApprovalStatus.Approved;
            store.RejectionReason = null;
            store.ReviewedAt = DateTime.UtcNow;
            store.ReviewedByAccountId = adminAccountId;

            _context.StoreReviews.Add(new StoreReview
            {
                StoreId = store.AccountId,
                AdminAccountId = adminAccountId,
                Action = StoreReviewAction.Approved
            });

            await _context.SaveChangesAsync();
            return AdminOperationResult.Succeeded;
        }

        public async Task<AdminOperationResult> RejectStoreAsync(
            string id,
            string reason,
            string adminAccountId)
        {
            var store = await _context.Stores.FindAsync(id);

            if (store == null)
                return AdminOperationResult.NotFound;

            if (store.ApprovalStatus != StoreApprovalStatus.Pending)
                return AdminOperationResult.StoreNotPending;

            if (string.IsNullOrWhiteSpace(reason))
                return AdminOperationResult.RejectionReasonRequired;

            if (reason.Length > 1000)
                return AdminOperationResult.ReasonTooLong;

            var trimmedReason = reason.Trim();

            store.ApprovalStatus = StoreApprovalStatus.Rejected;
            store.RejectionReason = trimmedReason;
            store.ReviewedAt = DateTime.UtcNow;
            store.ReviewedByAccountId = adminAccountId;

            _context.StoreReviews.Add(new StoreReview
            {
                StoreId = store.AccountId,
                AdminAccountId = adminAccountId,
                Action = StoreReviewAction.Rejected,
                Reason = trimmedReason
            });

            await _context.SaveChangesAsync();
            return AdminOperationResult.Succeeded;
        }

        public async Task<AdminOperationResult> SuspendStoreAsync(
            string id,
            string? reason,
            string adminAccountId)
        {
            var store = await _context.Stores.FindAsync(id);

            if (store == null)
                return AdminOperationResult.NotFound;

            if (store.ApprovalStatus != StoreApprovalStatus.Approved)
                return AdminOperationResult.StoreNotApproved;

            if (reason?.Length > 1000)
                return AdminOperationResult.ReasonTooLong;

            var trimmedReason = string.IsNullOrWhiteSpace(reason)
                ? null
                : reason.Trim();

            store.ApprovalStatus = StoreApprovalStatus.Suspended;
            store.RejectionReason = null;
            store.ReviewedAt = DateTime.UtcNow;
            store.ReviewedByAccountId = adminAccountId;

            _context.StoreReviews.Add(new StoreReview
            {
                StoreId = store.AccountId,
                AdminAccountId = adminAccountId,
                Action = StoreReviewAction.Suspended,
                Reason = trimmedReason
            });

            await _context.SaveChangesAsync();
            return AdminOperationResult.Succeeded;
        }

        public async Task<AdminOperationResult> ReapproveStoreAsync(
            string id,
            string adminAccountId)
        {
            var store = await _context.Stores.FindAsync(id);

            if (store == null)
                return AdminOperationResult.NotFound;

            if (store.ApprovalStatus != StoreApprovalStatus.Suspended)
                return AdminOperationResult.StoreNotSuspended;

            store.ApprovalStatus = StoreApprovalStatus.Approved;
            store.RejectionReason = null;
            store.ReviewedAt = DateTime.UtcNow;
            store.ReviewedByAccountId = adminAccountId;

            _context.StoreReviews.Add(new StoreReview
            {
                StoreId = store.AccountId,
                AdminAccountId = adminAccountId,
                Action = StoreReviewAction.Approved
            });

            await _context.SaveChangesAsync();
            return AdminOperationResult.Succeeded;
        }

        public Task<List<Category>> GetCategoriesAsync()
        {
            return _context.Categories
                .OrderBy(c => c.Name)
                .ToListAsync();
        }

        public async Task<AdminOperationResult> CreateCategoryAsync(string name)
        {
            var trimmedName = name.Trim();

            if (await _context.Categories.AnyAsync(c => c.Name == trimmedName))
                return AdminOperationResult.DuplicateCategoryName;

            _context.Categories.Add(new Category { Name = trimmedName });
            await _context.SaveChangesAsync();

            return AdminOperationResult.Succeeded;
        }

        public async Task<AdminOperationResult> EditCategoryAsync(
            int id,
            string name)
        {
            var category = await _context.Categories
                .FirstOrDefaultAsync(c => c.Id == id);

            if (category == null)
                return AdminOperationResult.NotFound;

            var trimmedName = name.Trim();

            if (await _context.Categories.AnyAsync(
                c => c.Id != id && c.Name == trimmedName))
            {
                return AdminOperationResult.DuplicateCategoryName;
            }

            category.Name = trimmedName;
            await _context.SaveChangesAsync();

            return AdminOperationResult.Succeeded;
        }

        public async Task<AdminOperationResult> DeleteCategoryAsync(int id)
        {
            var category = await _context.Categories
                .FirstOrDefaultAsync(c => c.Id == id);

            if (category == null)
                return AdminOperationResult.NotFound;

            _context.Categories.Remove(category);
            await _context.SaveChangesAsync();

            return AdminOperationResult.Succeeded;
        }
    }
}
