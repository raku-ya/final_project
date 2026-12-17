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
using Xunit;

namespace FinalProject.Tests;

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

    [Fact]
    public async Task UploadCover_ReturnsChallenge_WhenUserMissing()
    {
        var (controller, _) = CreateController(userId: null);

        var result = await controller.UploadCover(null, CancellationToken.None);

        Assert.IsType<ChallengeResult>(result);
    }

    [Fact]
    public async Task UploadCover_ReturnsNotFound_WhenServiceReturnsNotFound()
    {
        var (controller, _) = CreateController(status: ImageUploadStatus.NotFound);

        var result = await controller.UploadCover(null, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Theory]
    [InlineData(ImageUploadStatus.FileTooLarge, "Error", "Images must be 5 MB or smaller.")]
    [InlineData(ImageUploadStatus.InvalidImage, "Error", "Upload a valid JPEG, PNG, or WebP image within the allowed dimensions.")]
    [InlineData(ImageUploadStatus.StorageFailed, "Error", "The image could not be stored. Please try again later.")]
    [InlineData(ImageUploadStatus.Succeeded, "Success", "Image uploaded successfully.")]
    public async Task UploadCover_RedirectsToEditProfile_WithExpectedTempData(
        ImageUploadStatus status,
        string tempDataKey,
        string expectedMessage)
    {
        var (controller, service) = CreateController(userId: "store-42", status: status);

        var result = await controller.UploadCover(null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(StoreController.EditProfile), redirect.ActionName);
        Assert.Equal("Store", redirect.ControllerName);
        Assert.Equal("store-42", service.LastOwnerId);
        Assert.Equal(expectedMessage, controller.TempData[tempDataKey]);
    }

    [Fact]
    public async Task UploadItemImage_ReturnsChallenge_WhenUserMissing()
    {
        var (controller, _) = CreateController(userId: null);

        var result = await controller.UploadItemImage(7, null, CancellationToken.None);

        Assert.IsType<ChallengeResult>(result);
    }

    [Fact]
    public async Task UploadItemImage_ReturnsNotFound_WhenServiceReturnsNotFound()
    {
        var (controller, _) = CreateController(status: ImageUploadStatus.NotFound);

        var result = await controller.UploadItemImage(7, null, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Theory]
    [InlineData(ImageUploadStatus.FileTooLarge, "Error")]
    [InlineData(ImageUploadStatus.InvalidImage, "Error")]
    [InlineData(ImageUploadStatus.StorageFailed, "Error")]
    [InlineData(ImageUploadStatus.Succeeded, "Success")]
    public async Task UploadItemImage_RedirectsToIndex_WithExpectedTempDataKey(
        ImageUploadStatus status,
        string expectedKey)
    {
        var (controller, service) = CreateController(userId: "store-7", status: status);

        var result = await controller.UploadItemImage(99, null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(StoreController.Index), redirect.ActionName);
        Assert.Equal("Store", redirect.ControllerName);
        Assert.Equal("store-7", service.LastOwnerId);
        Assert.Equal(99, service.LastItemId);
        Assert.True(controller.TempData.ContainsKey(expectedKey));
    }

    [Fact]
    public async Task RemoveCover_HandlesChallengeNotFoundFailureAndSuccess()
    {
        var (unauth, _) = CreateController(userId: null);
        Assert.IsType<ChallengeResult>(await unauth.RemoveCover(CancellationToken.None));

        var (missing, _) = CreateController(status: ImageUploadStatus.NotFound);
        Assert.IsType<NotFoundResult>(await missing.RemoveCover(CancellationToken.None));

        var (failed, _) = CreateController(status: ImageUploadStatus.StorageFailed);
        var failRedirect = Assert.IsType<RedirectToActionResult>(await failed.RemoveCover(CancellationToken.None));
        Assert.Equal(nameof(StoreController.EditProfile), failRedirect.ActionName);
        Assert.Equal("Store", failRedirect.ControllerName);
        Assert.Equal("The image could not be removed. Please try again.", failed.TempData["Error"]);

        var (ok, _) = CreateController(status: ImageUploadStatus.Succeeded);
        var okRedirect = Assert.IsType<RedirectToActionResult>(await ok.RemoveCover(CancellationToken.None));
        Assert.Equal(nameof(StoreController.EditProfile), okRedirect.ActionName);
        Assert.Equal("Store", okRedirect.ControllerName);
        Assert.Equal("Image removed.", ok.TempData["Success"]);
    }

    [Fact]
    public async Task RemoveItemImage_HandlesChallengeNotFoundFailureAndSuccess()
    {
        var (unauth, _) = CreateController(userId: null);
        Assert.IsType<ChallengeResult>(await unauth.RemoveItemImage(5, CancellationToken.None));

        var (missing, _) = CreateController(status: ImageUploadStatus.NotFound);
        Assert.IsType<NotFoundResult>(await missing.RemoveItemImage(5, CancellationToken.None));

        var (failed, failedService) = CreateController(userId: "store-5", status: ImageUploadStatus.StorageFailed);
        var failRedirect = Assert.IsType<RedirectToActionResult>(await failed.RemoveItemImage(5, CancellationToken.None));
        Assert.Equal(nameof(StoreController.Index), failRedirect.ActionName);
        Assert.Equal("Store", failRedirect.ControllerName);
        Assert.Equal("store-5", failedService.LastOwnerId);
        Assert.Equal(5, failedService.LastItemId);
        Assert.Equal("The image could not be removed. Please try again.", failed.TempData["Error"]);

        var (ok, _) = CreateController(status: ImageUploadStatus.Succeeded);
        var okRedirect = Assert.IsType<RedirectToActionResult>(await ok.RemoveItemImage(5, CancellationToken.None));
        Assert.Equal(nameof(StoreController.Index), okRedirect.ActionName);
        Assert.Equal("Store", okRedirect.ControllerName);
        Assert.Equal("Image removed.", ok.TempData["Success"]);
    }
}