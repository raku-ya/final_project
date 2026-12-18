using System.Security.Claims;
using FinalProject.Controllers;
using FinalProject.Models;
using FinalProject.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinalProject.Tests;

[TestFixture]
public class StoreImagesControllerTests
{
    private sealed class FakeImageUploadService : IImageUploadService
    {
        public ImageUploadResult NextResult { get; set; } = new(ImageUploadStatus.Succeeded);
        public string? LastOwnerId { get; private set; }
        public long? LastItemId { get; private set; }

        public Task<ImageUploadResult> UploadCoverAsync(
            string ownerId,
            IFormFile? file,
            CancellationToken cancellationToken = default)
        {
            LastOwnerId = ownerId;
            return Task.FromResult(NextResult);
        }

        public Task<ImageUploadResult> UploadItemImageAsync(
            string ownerId,
            long itemId,
            IFormFile? file,
            CancellationToken cancellationToken = default)
        {
            LastOwnerId = ownerId;
            LastItemId = itemId;
            return Task.FromResult(NextResult);
        }

        public Task<ImageUploadResult> RemoveCoverAsync(
            string ownerId,
            CancellationToken cancellationToken = default)
        {
            LastOwnerId = ownerId;
            return Task.FromResult(NextResult);
        }

        public Task<ImageUploadResult> RemoveItemImageAsync(
            string ownerId,
            long itemId,
            CancellationToken cancellationToken = default)
        {
            LastOwnerId = ownerId;
            LastItemId = itemId;
            return Task.FromResult(NextResult);
        }
    }

    private sealed class StubTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context)
            => new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private sealed class StubUserStore : IUserStore<Account>
    {
        public void Dispose() { }
        public Task<IdentityResult> CreateAsync(Account user, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<IdentityResult> DeleteAsync(Account user, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<Account?> FindByIdAsync(string userId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<Account?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<string?> GetNormalizedUserNameAsync(Account user, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<string> GetUserIdAsync(Account user, CancellationToken cancellationToken) => Task.FromResult(user.Id);
        public Task<string?> GetUserNameAsync(Account user, CancellationToken cancellationToken) => Task.FromResult(user.UserName);
        public Task SetNormalizedUserNameAsync(Account user, string? normalizedName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SetUserNameAsync(Account user, string? userName, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IdentityResult> UpdateAsync(Account user, CancellationToken cancellationToken) => throw new NotImplementedException();
    }

    private static (StoreImagesController Controller, FakeImageUploadService Service) CreateController(
        string? userId = "store-1",
        ImageUploadStatus status = ImageUploadStatus.Succeeded)
    {
        var service = new FakeImageUploadService
        {
            NextResult = new ImageUploadResult(status)
        };

        var userManager = new UserManager<Account>(
            new StubUserStore(),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<Account>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            null!,
            NullLogger<UserManager<Account>>.Instance);

        var httpContext = new DefaultHttpContext();
        if (userId != null)
        {
            httpContext.User = new ClaimsPrincipal(
                new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, userId)],
                    authenticationType: "TestAuth"));
        }

        var controller = new StoreImagesController(service, userManager)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new StubTempDataProvider())
        };

        return (controller, service);
    }

    [Test]
    public async Task UploadCover_ReturnsChallenge_WhenUserMissing()
    {
        var (controller, _) = CreateController(userId: null);

        var result = await controller.UploadCover(null, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<ChallengeResult>());
    }

    [Test]
    public async Task UploadCover_ReturnsNotFound_WhenServiceReturnsNotFound()
    {
        var (controller, _) = CreateController(status: ImageUploadStatus.NotFound);

        var result = await controller.UploadCover(null, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    [TestCase(ImageUploadStatus.FileTooLarge, "Error", "Images must be 5 MB or smaller.")]
    [TestCase(ImageUploadStatus.InvalidImage, "Error", "Upload a valid JPEG, PNG, or WebP image within the allowed dimensions.")]
    [TestCase(ImageUploadStatus.StorageFailed, "Error", "The image could not be stored. Please try again later.")]
    [TestCase(ImageUploadStatus.Succeeded, "Success", "Image uploaded successfully.")]
    public async Task UploadCover_RedirectsToEditProfile_WithExpectedTempData(
        ImageUploadStatus status,
        string tempDataKey,
        string expectedMessage)
    {
        var (controller, service) = CreateController(userId: "store-42", status: status);

        var result = await controller.UploadCover(null, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        var redirect = (RedirectToActionResult)result;
        Assert.That(redirect.ActionName, Is.EqualTo(nameof(StoreController.EditProfile)));
        Assert.That(redirect.ControllerName, Is.EqualTo("Store"));
        Assert.That(service.LastOwnerId, Is.EqualTo("store-42"));
        Assert.That(controller.TempData[tempDataKey], Is.EqualTo(expectedMessage));
    }

    [Test]
    public async Task UploadItemImage_ReturnsChallenge_WhenUserMissing()
    {
        var (controller, _) = CreateController(userId: null);

        var result = await controller.UploadItemImage(7, null, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<ChallengeResult>());
    }

    [Test]
    public async Task UploadItemImage_ReturnsNotFound_WhenServiceReturnsNotFound()
    {
        var (controller, _) = CreateController(status: ImageUploadStatus.NotFound);

        var result = await controller.UploadItemImage(7, null, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    [TestCase(ImageUploadStatus.FileTooLarge, "Error")]
    [TestCase(ImageUploadStatus.InvalidImage, "Error")]
    [TestCase(ImageUploadStatus.StorageFailed, "Error")]
    [TestCase(ImageUploadStatus.Succeeded, "Success")]
    public async Task UploadItemImage_RedirectsToIndex_WithExpectedTempDataKey(
        ImageUploadStatus status,
        string expectedKey)
    {
        var (controller, service) = CreateController(userId: "store-7", status: status);

        var result = await controller.UploadItemImage(99, null, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        var redirect = (RedirectToActionResult)result;
        Assert.That(redirect.ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(redirect.ControllerName, Is.EqualTo("Store"));
        Assert.That(service.LastOwnerId, Is.EqualTo("store-7"));
        Assert.That(service.LastItemId, Is.EqualTo(99));
        Assert.That(controller.TempData.ContainsKey(expectedKey), Is.True);
    }

    [Test]
    public async Task RemoveCover_HandlesChallengeNotFoundFailureAndSuccess()
    {
        var (unauth, _) = CreateController(userId: null);
        Assert.That(await unauth.RemoveCover(CancellationToken.None), Is.InstanceOf<ChallengeResult>());

        var (missing, _) = CreateController(status: ImageUploadStatus.NotFound);
        Assert.That(await missing.RemoveCover(CancellationToken.None), Is.InstanceOf<NotFoundResult>());

        var (failed, _) = CreateController(status: ImageUploadStatus.StorageFailed);
        var failResult = await failed.RemoveCover(CancellationToken.None);
        Assert.That(failResult, Is.InstanceOf<RedirectToActionResult>());
        var failRedirect = (RedirectToActionResult)failResult;
        Assert.That(failRedirect.ActionName, Is.EqualTo(nameof(StoreController.EditProfile)));
        Assert.That(failRedirect.ControllerName, Is.EqualTo("Store"));
        Assert.That(failed.TempData["Error"], Is.EqualTo("The image could not be removed. Please try again."));

        var (ok, _) = CreateController(status: ImageUploadStatus.Succeeded);
        var okResult = await ok.RemoveCover(CancellationToken.None);
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        var okRedirect = (RedirectToActionResult)okResult;
        Assert.That(okRedirect.ActionName, Is.EqualTo(nameof(StoreController.EditProfile)));
        Assert.That(okRedirect.ControllerName, Is.EqualTo("Store"));
        Assert.That(ok.TempData["Success"], Is.EqualTo("Image removed."));
    }

    [Test]
    public async Task RemoveItemImage_HandlesChallengeNotFoundFailureAndSuccess()
    {
        var (unauth, _) = CreateController(userId: null);
        Assert.That(await unauth.RemoveItemImage(5, CancellationToken.None), Is.InstanceOf<ChallengeResult>());

        var (missing, _) = CreateController(status: ImageUploadStatus.NotFound);
        Assert.That(await missing.RemoveItemImage(5, CancellationToken.None), Is.InstanceOf<NotFoundResult>());

        var (failed, failedService) = CreateController(userId: "store-5", status: ImageUploadStatus.StorageFailed);
        var failResult = await failed.RemoveItemImage(5, CancellationToken.None);
        Assert.That(failResult, Is.InstanceOf<RedirectToActionResult>());
        var failRedirect = (RedirectToActionResult)failResult;
        Assert.That(failRedirect.ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(failRedirect.ControllerName, Is.EqualTo("Store"));
        Assert.That(failedService.LastOwnerId, Is.EqualTo("store-5"));
        Assert.That(failedService.LastItemId, Is.EqualTo(5));
        Assert.That(failed.TempData["Error"], Is.EqualTo("The image could not be removed. Please try again."));

        var (ok, _) = CreateController(status: ImageUploadStatus.Succeeded);
        var okResult = await ok.RemoveItemImage(5, CancellationToken.None);
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        var okRedirect = (RedirectToActionResult)okResult;
        Assert.That(okRedirect.ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(okRedirect.ControllerName, Is.EqualTo("Store"));
        Assert.That(ok.TempData["Success"], Is.EqualTo("Image removed."));
    }
}