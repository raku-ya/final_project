using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using FinalProject.Models;
using FinalProject.Services;
using FinalProject.ViewModels;

namespace FinalProject.Controllers
{
    [Authorize(Policy = "StoreOnly")]
    public class StoreController : Controller
    {
        private readonly IStoreService _storeService;
        private readonly UserManager<Account> _userManager;

        public StoreController(
            IStoreService storeService,
            UserManager<Account> userManager)
        {
            _storeService = storeService;
            _userManager = userManager;
        }

        private string GetAccountId()
        {
            return _userManager.GetUserId(User)!;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var model = await _storeService.GetIndexViewModelAsync(GetAccountId());

            if (model == null)
                return NotFound();

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> EditProfile()
        {
            var model = await _storeService.GetProfileViewModelAsync(GetAccountId());

            if (model == null)
                return NotFound();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditProfile(StoreProfileViewModel model)
        {
            if (!ModelState.IsValid)
            {
                var existingProfile = await _storeService.GetProfileViewModelAsync(
                    GetAccountId());

                if (existingProfile == null)
                    return NotFound();

                model.CoverImageUrl = existingProfile.CoverImageUrl;
                return View(model);
            }

            var result = await _storeService.UpdateProfileAsync(
                GetAccountId(),
                model);

            if (result.Status == StoreOperationStatus.NotFound)
                return NotFound();

            TempData["Success"] = "Store profile updated successfully.";
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> RegistrationStatus()
        {
            var store = await _storeService.GetRegistrationStatusAsync(
                GetAccountId());

            if (store == null)
                return NotFound();

            return View(store);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateItem(
            [Bind(Prefix = "NewItem")] StoreItemViewModel item)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(entry => entry.Value?.Errors.Count > 0)
                    .SelectMany(entry => entry.Value!.Errors.Select(error =>
                        $"{entry.Key}: {error.ErrorMessage}"));

                TempData["Error"] = string.Join(" | ", errors);
                return RedirectToAction(nameof(Index));
            }

            var result = await _storeService.CreateItemAsync(
                GetAccountId(),
                item);

            if (result.Status == StoreOperationStatus.NotFound)
                return NotFound();

            TempData["Success"] = "Item created successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditItem(long id, StoreItemViewModel model)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = "Please check the item details and price.";
                return RedirectToAction(nameof(Index));
            }

            var result = await _storeService.EditItemAsync(
                GetAccountId(),
                id,
                model);

            if (result.Status == StoreOperationStatus.NotFound)
                return NotFound();

            TempData["Success"] = "Item updated successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteItem(long id)
        {
            var result = await _storeService.DeleteItemAsync(
                GetAccountId(),
                id);

            if (result.Status == StoreOperationStatus.NotFound)
                return NotFound();

            TempData["Success"] = "Item deleted successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleItemAvailability(long id)
        {
            var result = await _storeService.ToggleItemAvailabilityAsync(
                GetAccountId(),
                id);

            if (result.Status == StoreOperationStatus.NotFound)
                return NotFound();

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateCategories(
            List<int> selectedCategoryIds)
        {
            var result = await _storeService.UpdateCategoriesAsync(
                GetAccountId(),
                selectedCategoryIds);

            if (result.Status == StoreOperationStatus.NotFound)
                return NotFound();

            if (result.Status == StoreOperationStatus.InvalidCategories)
            {
                TempData["Error"] = "One or more selected categories are invalid.";
                return RedirectToAction(nameof(Index));
            }

            TempData["Success"] = "Store categories updated.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateHours(
            List<StoreHourViewModel> hours)
        {
            var result = await _storeService.UpdateHoursAsync(
                GetAccountId(),
                hours);

            if (result.Status == StoreOperationStatus.NotFound)
                return NotFound();

            if (result.Status == StoreOperationStatus.InvalidHours)
            {
                TempData["Error"] = "Invalid operating hours submitted.";
                return RedirectToAction(nameof(Index));
            }

            if (result.Status == StoreOperationStatus.InvalidHour)
            {
                TempData["Error"] =
                    $"Invalid opening or closing time for {result.InvalidDayOfWeek}.";
                return RedirectToAction(nameof(Index));
            }

            TempData["Success"] = "Operating hours updated.";
            return RedirectToAction(nameof(Index));
        }
    }
}
