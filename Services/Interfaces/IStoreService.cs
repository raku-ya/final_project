using FinalProject.Models;
using FinalProject.ViewModels;

namespace FinalProject.Services
{
    public interface IStoreService
    {
        Task<StoreIndexViewModel?> GetIndexViewModelAsync(string accountId);

        Task<StoreProfileViewModel?> GetProfileViewModelAsync(string accountId);

        Task<Store?> GetRegistrationStatusAsync(string accountId);

        Task<StoreOperationResult> UpdateProfileAsync(
            string accountId,
            StoreProfileViewModel model);

        Task<StoreOperationResult> CreateItemAsync(
            string accountId,
            StoreItemViewModel item);

        Task<StoreOperationResult> EditItemAsync(
            string accountId,
            long id,
            StoreItemViewModel model);

        Task<StoreOperationResult> DeleteItemAsync(string accountId, long id);

        Task<StoreOperationResult> ToggleItemAvailabilityAsync(
            string accountId,
            long id);

        Task<StoreOperationResult> UpdateCategoriesAsync(
            string accountId,
            List<int> selectedCategoryIds);

        Task<StoreOperationResult> UpdateHoursAsync(
            string accountId,
            List<StoreHourViewModel>? hours);
    }
}
