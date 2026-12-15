using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using FinalProject.Models;
using FinalProject.Services;
using FinalProject.ViewModels;

namespace FinalProject.Controllers
{
    [Authorize(Policy = "AdminOnly")]
    public class AdminController : Controller
    {
        private readonly IAdminService _adminService;
        private readonly UserManager<Account> _userManager;

        public AdminController(
            IAdminService adminService,
            UserManager<Account> userManager)
        {
            _adminService = adminService;
            _userManager = userManager;
        }

        public async Task<IActionResult> PendingStores()
        {
            var stores = await _adminService.GetPendingStoresAsync();
            return View(stores);
        }

        public async Task<IActionResult> AllStores()
        {
            var stores = await _adminService.GetAllStoresAsync();
            return View(stores);
        }

        public IActionResult Index()
        {
            return View();
        }

        public async Task<IActionResult> StoreDetails(string id)
        {
            var store = await _adminService.GetStoreDetailsAsync(id);

            if (store == null)
                return NotFound();

            return View(store);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveStore(string id)
        {
            var result = await _adminService.ApproveStoreAsync(
                id,
                _userManager.GetUserId(User)!);

            if (result == AdminOperationResult.NotFound)
                return NotFound();

            if (result == AdminOperationResult.StoreNotPending)
                return BadRequest("Only pending stores can be approved.");

            return RedirectToAction(nameof(StoreDetails), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectStore(string id, string reason)
        {
            var result = await _adminService.RejectStoreAsync(
                id,
                reason,
                _userManager.GetUserId(User)!);

            if (result == AdminOperationResult.NotFound)
                return NotFound();

            if (result == AdminOperationResult.StoreNotPending)
                return BadRequest("Only pending stores can be rejected.");

            if (result == AdminOperationResult.RejectionReasonRequired)
            {
                TempData["Error"] = "A rejection reason is required.";
                return RedirectToAction(nameof(StoreDetails), new { id });
            }

            if (result == AdminOperationResult.ReasonTooLong)
            {
                TempData["Error"] = "The rejection reason cannot exceed 1000 characters.";
                return RedirectToAction(nameof(StoreDetails), new { id });
            }

            return RedirectToAction(nameof(StoreDetails), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SuspendStore(string id, string? reason)
        {
            var result = await _adminService.SuspendStoreAsync(
                id,
                reason,
                _userManager.GetUserId(User)!);

            if (result == AdminOperationResult.NotFound)
                return NotFound();

            if (result == AdminOperationResult.StoreNotApproved)
                return BadRequest("Only approved stores can be suspended.");

            if (result == AdminOperationResult.ReasonTooLong)
            {
                TempData["Error"] = "The reason cannot exceed 1000 characters.";
                return RedirectToAction(nameof(StoreDetails), new { id });
            }

            return RedirectToAction(nameof(StoreDetails), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReapproveStore(string id)
        {
            var result = await _adminService.ReapproveStoreAsync(
                id,
                _userManager.GetUserId(User)!);

            if (result == AdminOperationResult.NotFound)
                return NotFound();

            if (result == AdminOperationResult.StoreNotSuspended)
                return BadRequest("Only suspended stores can be reapproved.");

            return RedirectToAction(nameof(StoreDetails), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> Categories()
        {
            var categories = await _adminService.GetCategoriesAsync();
            return View(categories);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCategory(CategoryViewModel model)
        {
            if (!ModelState.IsValid)
                return RedirectToAction(nameof(Categories));

            var result = await _adminService.CreateCategoryAsync(model.Name);

            if (result == AdminOperationResult.DuplicateCategoryName)
            {
                TempData["Error"] = "That category already exists.";
                return RedirectToAction(nameof(Categories));
            }

            TempData["Success"] = "Category created.";
            return RedirectToAction(nameof(Categories));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCategory(CategoryViewModel model)
        {
            if (!ModelState.IsValid)
                return RedirectToAction(nameof(Categories));

            var result = await _adminService.EditCategoryAsync(
                model.Id,
                model.Name);

            if (result == AdminOperationResult.NotFound)
                return NotFound();

            if (result == AdminOperationResult.DuplicateCategoryName)
            {
                TempData["Error"] = "That category name is already in use.";
                return RedirectToAction(nameof(Categories));
            }

            TempData["Success"] = "Category updated.";
            return RedirectToAction(nameof(Categories));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            var result = await _adminService.DeleteCategoryAsync(id);

            if (result == AdminOperationResult.NotFound)
                return NotFound();

            TempData["Success"] = "Category deleted.";
            return RedirectToAction(nameof(Categories));
        }
    }
}
