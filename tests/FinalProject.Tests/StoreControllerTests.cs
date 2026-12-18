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

namespace FinalProject.Tests;

[TestFixture]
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

    [Test]
    public async Task Index_ReturnsNotFound_WhenModelIsNull()
    {
        var (controller, service) = CreateController();
        service.IndexViewModel = null;

        var result = await controller.Index();

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task Index_ReturnsViewWithModel_WhenFound()
    {
        var (controller, service) = CreateController("store-9");
        var model = new StoreIndexViewModel();
        service.IndexViewModel = model;

        var result = await controller.Index();

        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.SameAs(model));
        Assert.That(service.LastAccountId, Is.EqualTo("store-9"));
    }

    [Test]
    public async Task EditProfile_Get_ReturnsNotFoundOrView()
    {
        var (controller, service) = CreateController();
        service.ProfileViewModel = null;
        Assert.That(await controller.EditProfile(), Is.InstanceOf<NotFoundResult>());

        var profile = new StoreProfileViewModel { CoverImageUrl = "/img/cover.png" };
        service.ProfileViewModel = profile;
        var result = await controller.EditProfile();
        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.SameAs(profile));
    }

    [Test]
    public async Task EditProfile_Post_InvalidModelState_ReturnsNotFound_WhenExistingProfileMissing()
    {
        var (controller, service) = CreateController();
        controller.ModelState.AddModelError("Name", "Required");
        service.ProfileViewModel = null;

        var result = await controller.EditProfile(new StoreProfileViewModel());

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task EditProfile_Post_InvalidModelState_PreservesCoverImageUrlAndReturnsView()
    {
        var (controller, service) = CreateController();
        controller.ModelState.AddModelError("Name", "Required");
        service.ProfileViewModel = new StoreProfileViewModel { CoverImageUrl = "https://cdn.test/cover.webp" };
        var submitted = new StoreProfileViewModel();

        var result = await controller.EditProfile(submitted);

        Assert.That(result, Is.InstanceOf<ViewResult>());
        var view = (ViewResult)result;
        Assert.That(view.Model, Is.InstanceOf<StoreProfileViewModel>());
        Assert.That(((StoreProfileViewModel)view.Model!).CoverImageUrl, Is.EqualTo("https://cdn.test/cover.webp"));
    }

    [Test]
    public async Task EditProfile_Post_ValidModel_HandlesNotFoundAndSuccess()
    {
        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.That(await controller.EditProfile(new StoreProfileViewModel()), Is.InstanceOf<NotFoundResult>());

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var result = await controller.EditProfile(new StoreProfileViewModel());
        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)result).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Store profile updated successfully."));
    }

    [Test]
    public async Task RegistrationStatus_ReturnsNotFoundOrView()
    {
        var (controller, service) = CreateController();
        service.RegistrationStatusStore = null;
        Assert.That(await controller.RegistrationStatus(), Is.InstanceOf<NotFoundResult>());

        var store = new Store { AccountId = "store-1", Name = "Lagoon Stall" };
        service.RegistrationStatusStore = store;
        var result = await controller.RegistrationStatus();
        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.SameAs(store));
    }

    [Test]
    public async Task CreateItem_HandlesInvalidModelStateNotFoundAndSuccess()
    {
        var (invalidController, _) = CreateController();
        invalidController.ModelState.AddModelError("NewItem.Name", "Name is required");
        var invalidResult = await invalidController.CreateItem(new StoreItemViewModel());
        Assert.That(invalidResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)invalidResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(invalidController.TempData["Error"], Is.EqualTo("NewItem.Name: Name is required"));

        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.That(await controller.CreateItem(new StoreItemViewModel()), Is.InstanceOf<NotFoundResult>());

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okResult = await controller.CreateItem(new StoreItemViewModel());
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Item created successfully."));
    }

    [Test]
    public async Task EditItem_HandlesInvalidModelStateNotFoundAndSuccess()
    {
        var (invalidController, _) = CreateController();
        invalidController.ModelState.AddModelError("Price", "Invalid price");
        var invalidResult = await invalidController.EditItem(12, new StoreItemViewModel());
        Assert.That(invalidResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)invalidResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(invalidController.TempData["Error"], Is.EqualTo("Please check the item details and price."));

        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.That(await controller.EditItem(12, new StoreItemViewModel()), Is.InstanceOf<NotFoundResult>());

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okResult = await controller.EditItem(12, new StoreItemViewModel());
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(service.LastItemId, Is.EqualTo(12));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Item updated successfully."));
    }

    [Test]
    public async Task DeleteItem_HandlesNotFoundAndSuccess()
    {
        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.That(await controller.DeleteItem(8), Is.InstanceOf<NotFoundResult>());

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okResult = await controller.DeleteItem(8);
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(service.LastItemId, Is.EqualTo(8));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Item deleted successfully."));
    }

    [Test]
    public async Task ToggleItemAvailability_HandlesNotFoundAndSuccess()
    {
        var (controller, service) = CreateController();
        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.That(await controller.ToggleItemAvailability(3), Is.InstanceOf<NotFoundResult>());

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okResult = await controller.ToggleItemAvailability(3);
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(service.LastItemId, Is.EqualTo(3));
    }

    [Test]
    public async Task UpdateCategories_HandlesNotFoundInvalidAndSuccess()
    {
        var (controller, service) = CreateController();

        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.That(await controller.UpdateCategories([1, 2]), Is.InstanceOf<NotFoundResult>());

        service.NextResult = new StoreOperationResult(StoreOperationStatus.InvalidCategories);
        var invalidResult = await controller.UpdateCategories([999]);
        Assert.That(invalidResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)invalidResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(controller.TempData["Error"], Is.EqualTo("One or more selected categories are invalid."));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okResult = await controller.UpdateCategories([1, 2]);
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Store categories updated."));
    }

    [Test]
    public async Task UpdateHours_HandlesNotFoundInvalidHoursInvalidHourAndSuccess()
    {
        var (controller, service) = CreateController();

        service.NextResult = new StoreOperationResult(StoreOperationStatus.NotFound);
        Assert.That(await controller.UpdateHours([]), Is.InstanceOf<NotFoundResult>());

        service.NextResult = new StoreOperationResult(StoreOperationStatus.InvalidHours);
        var invalidHoursResult = await controller.UpdateHours([]);
        Assert.That(invalidHoursResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)invalidHoursResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(controller.TempData["Error"], Is.EqualTo("Invalid operating hours submitted."));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.InvalidHour)
        {
            InvalidDayOfWeek = DayOfWeek.Monday
        };
        var invalidHourResult = await controller.UpdateHours([]);
        Assert.That(invalidHourResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)invalidHourResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(controller.TempData["Error"], Is.EqualTo("Invalid opening or closing time for Monday."));

        service.NextResult = new StoreOperationResult(StoreOperationStatus.Succeeded);
        var okResult = await controller.UpdateHours([]);
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(StoreController.Index)));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Operating hours updated."));
    }
}