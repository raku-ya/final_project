using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Models.ViewModels;
using FinalProject.Services;

namespace FinalProject.Controllers
{
    public class HomeController : Controller
    {
        private readonly UserManager<Account> _userManager;
        private readonly IHomeService _homeService;

        public HomeController(
            UserManager<Account> userManager,
            IHomeService homeService)
        {
            _userManager = userManager;
            _homeService = homeService;
        }

        [AllowAnonymous]
        public async Task<IActionResult> Index()
        {
            if (User.Identity?.IsAuthenticated != true)
                return View();

            var account = await _userManager.GetUserAsync(User);

            if (account == null)
                return View();

            if (await _userManager.IsInRoleAsync(account, AppRoles.Admin))
                return RedirectToAction("Index", "Admin");

            var model = await _homeService.GetIndexViewModelAsync(
                Request.Query["search"].ToString(),
                Request.Query["categoryFilters"].ToArray(),
                Request.Query["categoryMatchMode"].ToString(),
                Request.Query["sortBy"].ToString());

            return View(model);
        }

        [AllowAnonymous]
        public async Task<IActionResult> StoreDetails(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return NotFound();

            string? customerAccountId = null;

            if (User.Identity?.IsAuthenticated == true)
            {
                var account = await _userManager.GetUserAsync(User);

                if (account != null &&
                    await _userManager.IsInRoleAsync(account, AppRoles.Customer))
                {
                    customerAccountId = account.Id;
                }
            }

            var model = await _homeService.GetStoreDetailsAsync(
                id,
                customerAccountId);

            if (model == null)
                return NotFound();

            return View(model);
        }

        [Authorize(Policy = "CustomerOnly")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveRating(
            string id,
            StoreRatingViewModel model)
        {
            if (!ModelState.IsValid)
            {
                TempData["RatingError"] =
                    "Please provide a valid rating between 1 and 5, with a comment no longer than 1000 characters.";

                return RedirectToAction(nameof(StoreDetails), new { id });
            }

            var accountId = _userManager.GetUserId(User);

            if (accountId == null)
                return Challenge();

            var result = await _homeService.SaveRatingAsync(
                id,
                accountId,
                model.Score,
                model.Comment);

            if (result == RatingSaveResult.StoreNotFound)
                return NotFound();

            if (result == RatingSaveResult.CustomerNotFound)
                return Forbid();

            if (result == RatingSaveResult.SaveFailed)
            {
                TempData["RatingError"] =
                    "Your rating could not be saved. Please try again.";
            }

            return RedirectToAction(nameof(StoreDetails), new { id });
        }
    }
}