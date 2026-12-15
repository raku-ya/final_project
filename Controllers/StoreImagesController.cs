using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using FinalProject.Models;
using FinalProject.Services;

namespace FinalProject.Controllers
{
    [Authorize(Policy = "StoreOnly")]
    [EnableRateLimiting("image-uploads")]
    [Route("store-images")]
    public sealed class StoreImagesController : Controller
    {
        private readonly IImageUploadService _imageUploadService;
        private readonly UserManager<Account> _userManager;

        public StoreImagesController(
            IImageUploadService imageUploadService,
            UserManager<Account> userManager)
        {
            _imageUploadService = imageUploadService;
            _userManager = userManager;
        }

        [HttpPost("cover")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(6_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 6_000_000)]
        public async Task<IActionResult> UploadCover(
            IFormFile? file,
            CancellationToken cancellationToken)
        {
            var ownerId = _userManager.GetUserId(User);

            if (ownerId == null)
                return Challenge();

            var result = await _imageUploadService.UploadCoverAsync(
                ownerId,
                file,
                cancellationToken);

            return HandleUploadResult(
                result,
                nameof(StoreController.EditProfile));
        }

        [HttpPost("items/{id:long}")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(6_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 6_000_000)]
        public async Task<IActionResult> UploadItemImage(
            long id,
            IFormFile? file,
            CancellationToken cancellationToken)
        {
            var ownerId = _userManager.GetUserId(User);

            if (ownerId == null)
                return Challenge();

            var result = await _imageUploadService.UploadItemImageAsync(
                ownerId,
                id,
                file,
                cancellationToken);

            return HandleUploadResult(result, nameof(StoreController.Index));
        }

        [HttpPost("cover/remove")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveCover(
            CancellationToken cancellationToken)
        {
            var ownerId = _userManager.GetUserId(User);

            if (ownerId == null)
                return Challenge();

            var result = await _imageUploadService.RemoveCoverAsync(
                ownerId,
                cancellationToken);

            return HandleRemoveResult(
                result,
                nameof(StoreController.EditProfile));
        }

        [HttpPost("items/{id:long}/remove")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveItemImage(
            long id,
            CancellationToken cancellationToken)
        {
            var ownerId = _userManager.GetUserId(User);

            if (ownerId == null)
                return Challenge();

            var result = await _imageUploadService.RemoveItemImageAsync(
                ownerId,
                id,
                cancellationToken);

            return HandleRemoveResult(result, nameof(StoreController.Index));
        }

        private IActionResult HandleUploadResult(
            ImageUploadResult result,
            string returnAction)
        {
            if (result.Status == ImageUploadStatus.NotFound)
                return NotFound();

            if (result.Status == ImageUploadStatus.FileTooLarge)
            {
                TempData["Error"] = "Images must be 5 MB or smaller.";
            }
            else if (result.Status == ImageUploadStatus.InvalidImage)
            {
                TempData["Error"] =
                    "Upload a valid JPEG, PNG, or WebP image within the allowed dimensions.";
            }
            else if (result.Status == ImageUploadStatus.StorageFailed)
            {
                TempData["Error"] =
                    "The image could not be stored. Please try again later.";
            }
            else
            {
                TempData["Success"] = "Image uploaded successfully.";
            }

            return RedirectToAction(returnAction, "Store");
        }

        private IActionResult HandleRemoveResult(
            ImageUploadResult result,
            string returnAction)
        {
            if (result.Status == ImageUploadStatus.NotFound)
                return NotFound();

            if (result.Status != ImageUploadStatus.Succeeded)
            {
                TempData["Error"] =
                    "The image could not be removed. Please try again.";
            }
            else
            {
                TempData["Success"] = "Image removed.";
            }

            return RedirectToAction(returnAction, "Store");
        }
    }
}
