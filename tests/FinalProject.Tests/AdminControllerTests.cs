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
public class AdminControllerTests
{
    private sealed class FakeAdminService : IAdminService
    {
        public List<Store> PendingStoresList { get; set; } = [];
        public List<Store> AllStoresList { get; set; } = [];
        public Store? StoreDetailsResult { get; set; }
        public List<Category> CategoriesList { get; set; } = [];
        public AdminOperationResult NextResult { get; set; } = AdminOperationResult.Succeeded;

        public string? LastAdminId { get; private set; }
        public string? LastStoreId { get; private set; }
        public string? LastReason { get; private set; }
        public int? LastCategoryId { get; private set; }
        public string? LastCategoryName { get; private set; }

        public Task<List<Store>> GetPendingStoresAsync()
            => Task.FromResult(PendingStoresList);

        public Task<List<Store>> GetAllStoresAsync()
            => Task.FromResult(AllStoresList);

        public Task<Store?> GetStoreDetailsAsync(string id)
        {
            LastStoreId = id;
            return Task.FromResult(StoreDetailsResult);
        }

        public Task<AdminOperationResult> ApproveStoreAsync(string id, string adminId)
        {
            LastStoreId = id;
            LastAdminId = adminId;
            return Task.FromResult(NextResult);
        }

        public Task<AdminOperationResult> RejectStoreAsync(string id, string reason, string adminId)
        {
            LastStoreId = id;
            LastReason = reason;
            LastAdminId = adminId;
            return Task.FromResult(NextResult);
        }

        public Task<AdminOperationResult> SuspendStoreAsync(string id, string? reason, string adminId)
        {
            LastStoreId = id;
            LastReason = reason;
            LastAdminId = adminId;
            return Task.FromResult(NextResult);
        }

        public Task<AdminOperationResult> ReapproveStoreAsync(string id, string adminId)
        {
            LastStoreId = id;
            LastAdminId = adminId;
            return Task.FromResult(NextResult);
        }

        public Task<List<Category>> GetCategoriesAsync()
            => Task.FromResult(CategoriesList);

        public Task<AdminOperationResult> CreateCategoryAsync(string name)
        {
            LastCategoryName = name;
            return Task.FromResult(NextResult);
        }

        public Task<AdminOperationResult> EditCategoryAsync(int id, string name)
        {
            LastCategoryId = id;
            LastCategoryName = name;
            return Task.FromResult(NextResult);
        }

        public Task<AdminOperationResult> DeleteCategoryAsync(int id)
        {
            LastCategoryId = id;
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

    private static (AdminController Controller, FakeAdminService Service) CreateController(
        string adminId = "admin-1")
    {
        var service = new FakeAdminService();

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
                    [new Claim(ClaimTypes.NameIdentifier, adminId)],
                    authenticationType: "TestAuth"))
        };

        var controller = new AdminController(service, userManager)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new StubTempDataProvider())
        };

        return (controller, service);
    }

    [Test]
    public async Task PendingStores_AllStores_Index_AndCategories_ReturnViews()
    {
        var (controller, service) = CreateController();
        service.PendingStoresList = [new Store { AccountId = "s1", Name = "Pending" }];
        service.AllStoresList = [new Store { AccountId = "s2", Name = "All" }];
        service.CategoriesList = [new Category { Id = 1, Name = "Drinks" }];

        var pendingResult = await controller.PendingStores();
        Assert.That(pendingResult, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)pendingResult).Model, Is.SameAs(service.PendingStoresList));

        var allResult = await controller.AllStores();
        Assert.That(allResult, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)allResult).Model, Is.SameAs(service.AllStoresList));

        Assert.That(controller.Index(), Is.InstanceOf<ViewResult>());

        var categoriesResult = await controller.Categories();
        Assert.That(categoriesResult, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)categoriesResult).Model, Is.SameAs(service.CategoriesList));
    }

    [Test]
    public async Task StoreDetails_ReturnsNotFoundOrView()
    {
        var (controller, service) = CreateController();
        service.StoreDetailsResult = null;
        Assert.That(await controller.StoreDetails("missing"), Is.InstanceOf<NotFoundResult>());

        var store = new Store { AccountId = "store-1", Name = "Lagoon Stall" };
        service.StoreDetailsResult = store;
        var result = await controller.StoreDetails("store-1");
        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.SameAs(store));
        Assert.That(service.LastStoreId, Is.EqualTo("store-1"));
    }

    [Test]
    public async Task ApproveStore_HandlesNotFoundNotPendingAndSuccess()
    {
        var (controller, service) = CreateController("admin-9");

        service.NextResult = AdminOperationResult.NotFound;
        Assert.That(await controller.ApproveStore("s1"), Is.InstanceOf<NotFoundResult>());

        service.NextResult = AdminOperationResult.StoreNotPending;
        var badResult = await controller.ApproveStore("s1");
        Assert.That(badResult, Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(((BadRequestObjectResult)badResult).Value, Is.EqualTo("Only pending stores can be approved."));

        service.NextResult = AdminOperationResult.Succeeded;
        var okResult = await controller.ApproveStore("s1");
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        var redirect = (RedirectToActionResult)okResult;
        Assert.That(redirect.ActionName, Is.EqualTo(nameof(AdminController.StoreDetails)));
        Assert.That(redirect.RouteValues?["id"], Is.EqualTo("s1"));
        Assert.That(service.LastAdminId, Is.EqualTo("admin-9"));
    }

    [Test]
    public async Task RejectStore_HandlesAllResultBranches()
    {
        var (controller, service) = CreateController("admin-2");

        service.NextResult = AdminOperationResult.NotFound;
        Assert.That(await controller.RejectStore("s1", "bad"), Is.InstanceOf<NotFoundResult>());

        service.NextResult = AdminOperationResult.StoreNotPending;
        var badResult = await controller.RejectStore("s1", "bad");
        Assert.That(badResult, Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(((BadRequestObjectResult)badResult).Value, Is.EqualTo("Only pending stores can be rejected."));

        service.NextResult = AdminOperationResult.RejectionReasonRequired;
        var reqResult = await controller.RejectStore("s1", "");
        Assert.That(reqResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)reqResult).ActionName, Is.EqualTo(nameof(AdminController.StoreDetails)));
        Assert.That(controller.TempData["Error"], Is.EqualTo("A rejection reason is required."));

        service.NextResult = AdminOperationResult.ReasonTooLong;
        var longResult = await controller.RejectStore("s1", "long");
        Assert.That(longResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)longResult).ActionName, Is.EqualTo(nameof(AdminController.StoreDetails)));
        Assert.That(controller.TempData["Error"], Is.EqualTo("The rejection reason cannot exceed 1000 characters."));

        service.NextResult = AdminOperationResult.Succeeded;
        var okResult = await controller.RejectStore("s1", "valid reason");
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        var okRedirect = (RedirectToActionResult)okResult;
        Assert.That(okRedirect.ActionName, Is.EqualTo(nameof(AdminController.StoreDetails)));
        Assert.That(okRedirect.RouteValues?["id"], Is.EqualTo("s1"));
        Assert.That(service.LastReason, Is.EqualTo("valid reason"));
        Assert.That(service.LastAdminId, Is.EqualTo("admin-2"));
    }

    [Test]
    public async Task SuspendStore_HandlesAllResultBranches()
    {
        var (controller, service) = CreateController("admin-3");

        service.NextResult = AdminOperationResult.NotFound;
        Assert.That(await controller.SuspendStore("s1", "reason"), Is.InstanceOf<NotFoundResult>());

        service.NextResult = AdminOperationResult.StoreNotApproved;
        var badResult = await controller.SuspendStore("s1", "reason");
        Assert.That(badResult, Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(((BadRequestObjectResult)badResult).Value, Is.EqualTo("Only approved stores can be suspended."));

        service.NextResult = AdminOperationResult.ReasonTooLong;
        var longResult = await controller.SuspendStore("s1", "long");
        Assert.That(longResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)longResult).ActionName, Is.EqualTo(nameof(AdminController.StoreDetails)));
        Assert.That(controller.TempData["Error"], Is.EqualTo("The reason cannot exceed 1000 characters."));

        service.NextResult = AdminOperationResult.Succeeded;
        var okResult = await controller.SuspendStore("s1", "policy");
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        var okRedirect = (RedirectToActionResult)okResult;
        Assert.That(okRedirect.ActionName, Is.EqualTo(nameof(AdminController.StoreDetails)));
        Assert.That(okRedirect.RouteValues?["id"], Is.EqualTo("s1"));
        Assert.That(service.LastReason, Is.EqualTo("policy"));
        Assert.That(service.LastAdminId, Is.EqualTo("admin-3"));
    }

    [Test]
    public async Task ReapproveStore_HandlesNotFoundNotSuspendedAndSuccess()
    {
        var (controller, service) = CreateController("admin-4");

        service.NextResult = AdminOperationResult.NotFound;
        Assert.That(await controller.ReapproveStore("s1"), Is.InstanceOf<NotFoundResult>());

        service.NextResult = AdminOperationResult.StoreNotSuspended;
        var badResult = await controller.ReapproveStore("s1");
        Assert.That(badResult, Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(((BadRequestObjectResult)badResult).Value, Is.EqualTo("Only suspended stores can be reapproved."));

        service.NextResult = AdminOperationResult.Succeeded;
        var okResult = await controller.ReapproveStore("s1");
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        var redirect = (RedirectToActionResult)okResult;
        Assert.That(redirect.ActionName, Is.EqualTo(nameof(AdminController.StoreDetails)));
        Assert.That(redirect.RouteValues?["id"], Is.EqualTo("s1"));
        Assert.That(service.LastAdminId, Is.EqualTo("admin-4"));
    }

    [Test]
    public async Task CreateCategory_HandlesInvalidModelStateDuplicateAndSuccess()
    {
        var (invalidController, invalidService) = CreateController();
        invalidController.ModelState.AddModelError("Name", "Required");
        var invalidResult = await invalidController.CreateCategory(new CategoryViewModel());
        Assert.That(invalidResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)invalidResult).ActionName, Is.EqualTo(nameof(AdminController.Categories)));
        Assert.That(invalidService.LastCategoryName, Is.Null);

        var (controller, service) = CreateController();

        service.NextResult = AdminOperationResult.DuplicateCategoryName;
        var dupResult = await controller.CreateCategory(new CategoryViewModel { Name = "Drinks" });
        Assert.That(dupResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)dupResult).ActionName, Is.EqualTo(nameof(AdminController.Categories)));
        Assert.That(controller.TempData["Error"], Is.EqualTo("That category already exists."));

        service.NextResult = AdminOperationResult.Succeeded;
        var okResult = await controller.CreateCategory(new CategoryViewModel { Name = "Desserts" });
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(AdminController.Categories)));
        Assert.That(service.LastCategoryName, Is.EqualTo("Desserts"));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Category created."));
    }

    [Test]
    public async Task EditCategory_HandlesInvalidModelStateNotFoundDuplicateAndSuccess()
    {
        var (invalidController, invalidService) = CreateController();
        invalidController.ModelState.AddModelError("Name", "Required");
        var invalidResult = await invalidController.EditCategory(new CategoryViewModel());
        Assert.That(invalidResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)invalidResult).ActionName, Is.EqualTo(nameof(AdminController.Categories)));
        Assert.That(invalidService.LastCategoryId, Is.Null);

        var (controller, service) = CreateController();

        service.NextResult = AdminOperationResult.NotFound;
        Assert.That(
            await controller.EditCategory(new CategoryViewModel { Id = 4, Name = "Meals" }),
            Is.InstanceOf<NotFoundResult>());

        service.NextResult = AdminOperationResult.DuplicateCategoryName;
        var dupResult = await controller.EditCategory(new CategoryViewModel { Id = 4, Name = "Drinks" });
        Assert.That(dupResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)dupResult).ActionName, Is.EqualTo(nameof(AdminController.Categories)));
        Assert.That(controller.TempData["Error"], Is.EqualTo("That category name is already in use."));

        service.NextResult = AdminOperationResult.Succeeded;
        var okResult = await controller.EditCategory(new CategoryViewModel { Id = 4, Name = "Rice Meals" });
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(AdminController.Categories)));
        Assert.That(service.LastCategoryId, Is.EqualTo(4));
        Assert.That(service.LastCategoryName, Is.EqualTo("Rice Meals"));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Category updated."));
    }

    [Test]
    public async Task DeleteCategory_HandlesNotFoundAndSuccess()
    {
        var (controller, service) = CreateController();

        service.NextResult = AdminOperationResult.NotFound;
        Assert.That(await controller.DeleteCategory(9), Is.InstanceOf<NotFoundResult>());

        service.NextResult = AdminOperationResult.Succeeded;
        var okResult = await controller.DeleteCategory(9);
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)okResult).ActionName, Is.EqualTo(nameof(AdminController.Categories)));
        Assert.That(service.LastCategoryId, Is.EqualTo(9));
        Assert.That(controller.TempData["Success"], Is.EqualTo("Category deleted."));
    }
}