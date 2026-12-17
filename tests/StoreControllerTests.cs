using System.Security.Claims;
using FinalProject.Controllers;
using FinalProject.Models;
using FinalProject.Services;
using FinalProject.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinalProject.Tests;

public class StoreControllerTests
{
    private sealed class FakeStoreService : IStoreService
    {
        public StoreIndexViewModel? IndexViewModel { get; set; }
        public StoreProfileViewModel? ProfileViewModel { get; set; }
        public Store? RegistrationStatusStore { get; set; }
        public StoreOperationResult NextResult { get; set; } = new(StoreOperationStatus.Succeeded);

        public string? LastAccountId { get; private set; }
        public long? LastItemId { get; private set; }

        public Task<StoreIndexViewModel?> GetIndexViewModelAsync(string accountId)
        {
            LastAccountId = accountId;
            return Task.FromResult(IndexViewModel);
        }

        public Task<StoreProfileViewModel?> GetProfileViewModelAsync(string accountId)
        {
            LastAccountId = accountId;
            return Task.FromResult(ProfileViewModel);
        }

        public Task<StoreOperationResult> UpdateProfileAsync(string accountId, StoreProfileViewModel model)
        {
            LastAccountId = accountId;
            return Task.FromResult(NextResult);
        }

        public Task<Store?> GetRegistrationStatusAsync(string accountId)
        {
            LastAccountId = accountId;
            return Task.FromResult(RegistrationStatusStore);
        }

        public Task<StoreOperationResult> CreateItemAsync(string accountId, StoreItemViewModel item)
        {
            LastAccountId = accountId;
            return Task.FromResult(NextResult);
        }

        public Task<StoreOperationResult> EditItemAsync(string accountId, long id, StoreItemViewModel model)
        {
            LastAccountId = accountId;
            LastItemId = id;
            return Task.FromResult(NextResult);
        }

        public Task<StoreOperationResult> DeleteItemAsync(string accountId, long id)
        {
            LastAccountId = accountId;
            LastItemId = id;
            return Task.FromResult(NextResult);
        }

        public Task<StoreOperationResult> ToggleItemAvailabilityAsync(string accountId, long id)
        {
            LastAccountId = accountId;
            LastItemId = id;
            return Task.FromResult(NextResult);
        }

        public Task<StoreOperationResult> UpdateCategoriesAsync(string accountId, List<int> selectedCategoryIds)
        {
            LastAccountId = accountId;
            return Task.FromResult(NextResult);
        }

        public Task<StoreOperationResult> UpdateHoursAsync(string accountId, List<StoreHourViewModel>? hours)
        {
            LastAccountId = accountId;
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

    private static (StoreController Controller, FakeStoreService Service) CreateController(
        string userId = "store-1")
    {
        var service = new FakeStoreService();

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

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, userId)],
                    authenticationType: "TestAuth"))
        };

        var controller = new StoreController(service, userManager)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new StubTempDataProvider())
        };

        return (controller, service);
    }

    [Fact]
    public async Task Index_ReturnsNotFound_WhenModelIsNull()
    {
        var (controller, service) = CreateController();
        service.IndexViewModel = null;

        var result = await controller.Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_ReturnsViewWithModel_WhenFound()
    {
        var (controller, service) = CreateController("store-9");
        var model = new StoreIndexViewModel();
        service.IndexViewModel = model;

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(model, view.Model);
        Assert.Equal("store-9", service.LastAccountId);
    }

    [Fact]
    public async Task EditProfile_Get_ReturnsNotFoundOrView()
    {
        var (controller, service) = CreateController();
        service.ProfileViewModel = null;
        Assert.IsType<NotFoundResult>(await controller.EditProfile());

        var profile = new StoreProfileViewModel { CoverImageUrl = "/img/cover.png" };
        service.ProfileViewModel = profile;
        var view = Assert.IsType<ViewResult>(await controller.EditProfile());
        Assert.Same(profile, view.Model);
    }

    [Fact]
    public async Task EditProfile_Post_InvalidModelState_ReturnsNotFound_WhenExistingProfileMissing()
    {
        var (controller, service) = CreateController();
        controller.ModelState.AddModelError("Name", "Required");
        service.ProfileViewModel = null;

        var result = await controller.EditProfile(new StoreProfileViewModel());

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task EditProfile_Post_InvalidModelState_PreservesCoverImageUrlAndReturnsView()
    {
        var (controller, service) = CreateController();
        controller.ModelState.AddModelError("Name", "Required");
        service.ProfileViewModel = new StoreProfileViewModel { CoverImageUrl = "https://cdn.test/cover.webp" };
        var submitted = new StoreProfileViewModel();

        var result = await controller.EditProfile(submitted);

        var view = Assert.IsType<ViewResult>(result);
        var returnedModel = Assert.IsType<StoreProfileViewModel>(view.Model);
        Assert.Equal("https://cdn.test/cover.webp", returnedModel.CoverImageUrl);
    }

    [Fact]
    public async Task EditProfile_Post_ValidModel_HandlesNotFoundAndSuccess()
    {
        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.EditProfile(new StoreProfileViewModel()));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.EditProfile(new StoreProfileViewModel()));
        Assert.Equal(nameof(StoreController.Index), redirect.ActionName);
        Assert.Equal("Store profile updated successfully.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task RegistrationStatus_ReturnsNotFoundOrView()
    {
        var (controller, service) = CreateController();
        service.RegistrationStatusStore = null;
        Assert.IsType<NotFoundResult>(await controller.RegistrationStatus());

        var store = new Store { AccountId = "store-1", Name = "Lagoon Stall" };
        service.RegistrationStatusStore = store;
        var view = Assert.IsType<ViewResult>(await controller.RegistrationStatus());
        Assert.Same(store, view.Model);
    }

    [Fact]
    public async Task CreateItem_HandlesInvalidModelStateNotFoundAndSuccess()
    {
        var (invalidController, _) = CreateController();
        invalidController.ModelState.AddModelError("NewItem.Name", "Name is required");
        var invalidRedirect = Assert.IsType<RedirectToActionResult>(await invalidController.CreateItem(new StoreItemViewModel()));
        Assert.Equal(nameof(StoreController.Index), invalidRedirect.ActionName);
        Assert.Equal("NewItem.Name: Name is required", invalidController.TempData["Error"]);

        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.CreateItem(new StoreItemViewModel()));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okRedirect = Assert.IsType<RedirectToActionResult>(await controller.CreateItem(new StoreItemViewModel()));
        Assert.Equal(nameof(StoreController.Index), okRedirect.ActionName);
        Assert.Equal("Item created successfully.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task EditItem_HandlesInvalidModelStateNotFoundAndSuccess()
    {
        var (invalidController, _) = CreateController();
        invalidController.ModelState.AddModelError("Price", "Invalid price");
        var invalidRedirect = Assert.IsType<RedirectToActionResult>(await invalidController.EditItem(12, new StoreItemViewModel()));
        Assert.Equal(nameof(StoreController.Index), invalidRedirect.ActionName);
        Assert.Equal("Please check the item details and price.", invalidController.TempData["Error"]);

        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.EditItem(12, new StoreItemViewModel()));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okRedirect = Assert.IsType<RedirectToActionResult>(await controller.EditItem(12, new StoreItemViewModel()));
        Assert.Equal(nameof(StoreController.Index), okRedirect.ActionName);
        Assert.Equal(12, service.LastItemId);
        Assert.Equal("Item updated successfully.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task DeleteItem_HandlesNotFoundAndSuccess()
    {
        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.DeleteItem(8));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.DeleteItem(8));
        Assert.Equal(nameof(StoreController.Index), redirect.ActionName);
        Assert.Equal(8, service.LastItemId);
        Assert.Equal("Item deleted successfully.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task ToggleItemAvailability_HandlesNotFoundAndSuccess()
    {
        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.ToggleItemAvailability(3));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.ToggleItemAvailability(3));
        Assert.Equal(nameof(StoreController.Index), redirect.ActionName);
        Assert.Equal(3, service.LastItemId);
    }

    [Fact]
    public async Task UpdateCategories_HandlesNotFoundInvalidAndSuccess()
    {
        var (controller, service) = CreateController();

        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.UpdateCategories([1, 2]));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.InvalidCategories);
        var invalidRedirect = Assert.IsType<RedirectToActionResult>(await controller.UpdateCategories([999]));
        Assert.Equal(nameof(StoreController.Index), invalidRedirect.ActionName);
        Assert.Equal("One or more selected categories are invalid.", controller.TempData["Error"]);

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okRedirect = Assert.IsType<RedirectToActionResult>(await controller.UpdateCategories([1, 2]));
        Assert.Equal(nameof(StoreController.Index), okRedirect.ActionName);
        Assert.Equal("Store categories updated.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task UpdateHours_HandlesNotFoundInvalidHoursInvalidHourAndSuccess()
    {
        var (controller, service) = CreateController();

        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.IsType<NotFoundResult>(await controller.UpdateHours([]));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.InvalidHours);
        var invalidHoursRedirect = Assert.IsType<RedirectToActionResult>(await controller.UpdateHours([]));
        Assert.Equal(nameof(StoreController.Index), invalidHoursRedirect.ActionName);
        Assert.Equal("Invalid operating hours submitted.", controller.TempData["Error"]);

        service.NextResult = new StoreOperationResult(StoreOperationStatus.InvalidHour)
        {
            InvalidDayOfWeek = DayOfWeek.Monday
        };
        var invalidHourRedirect = Assert.IsType<RedirectToActionResult>(await controller.UpdateHours([]));
        Assert.Equal(nameof(StoreController.Index), invalidHourRedirect.ActionName);
        Assert.Equal("Invalid opening or closing time for Monday.", controller.TempData["Error"]);

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okRedirect = Assert.IsType<RedirectToActionResult>(await controller.UpdateHours([]));
        Assert.Equal(nameof(StoreController.Index), okRedirect.ActionName);
        Assert.Equal("Operating hours updated.", controller.TempData["Success"]);
    }
}