using FinalProject.Models.Enums;
using FinalProject.Models.ViewModels;

namespace FinalProject.Services
{
    public interface IHomeService
    {
        Task<StoreApprovalStatus?> GetStoreApprovalStatusAsync(string accountId);

        Task<HomeIndexViewModel> GetIndexViewModelAsync(
            string? searchTerm,
            IEnumerable<string?> categoryFilterValues,
            string? categoryMatchMode,
            string? sortBy = null);

        Task<PublicStoreDetailsViewModel?> GetStoreDetailsAsync(
            string id,
            string? customerAccountId);

        Task<RatingSaveResult> SaveRatingAsync(
            string storeId,
            string customerAccountId,
            int score,
            string? comment);
    }
}