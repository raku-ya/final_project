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

    [Fact]
    public async Task PendingStores_AllStores_Index_AndCategories_ReturnViews()
    {
        var (controller, service) = CreateController();
        service.PendingStoresList = [new Store { AccountId = "s1", Name = "Pending" }];
        service.AllStoresList = [new Store { AccountId = "s2", Name = "All" }];
        service.CategoriesList = [new Category { Id = 1, Name = "Drinks" }];

        var pendingView = Assert.IsType<ViewResult>(await controller.PendingStores());
        Assert.Same(service.PendingStoresList, pendingView.Model);

        var allView = Assert.IsType<ViewResult>(await controller.AllStores());
        Assert.Same(service.AllStoresList, allView.Model);

        Assert.IsType<ViewResult>(controller.Index());

        var categoriesView = Assert.IsType<ViewResult>(await controller.Categories());
        Assert.Same(service.CategoriesList, categoriesView.Model);
    }

    [Fact]
    public async Task StoreDetails_ReturnsNotFoundOrView()
    {
        var (controller, service) = CreateController();
        service.StoreDetailsResult = null;
        Assert.IsType<NotFoundResult>(await controller.StoreDetails("missing"));

        var store = new Store { AccountId = "store-1", Name = "Lagoon Stall" };
        service.StoreDetailsResult = store;
        var view = Assert.IsType<ViewResult>(await controller.StoreDetails("store-1"));
        Assert.Same(store, view.Model);
        Assert.Equal("store-1", service.LastStoreId);
    }

    [Fact]
    public async Task ApproveStore_HandlesNotFoundNotPendingAndSuccess()
    {
        var (controller, service) = CreateController("admin-9");

        service.NextResult = AdminOperationResult.NotFound;
        Assert.IsType<NotFoundResult>(await controller.ApproveStore("s1"));

        service.NextResult = AdminOperationResult.StoreNotPending;
        var badRequest = Assert.IsType<BadRequestObjectResult>(await controller.ApproveStore("s1"));
        Assert.Equal("Only pending stores can be approved.", badRequest.Value);

        service.NextResult = AdminOperationResult.Succeeded;
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.ApproveStore("s1"));
        Assert.Equal(nameof(AdminController.StoreDetails), redirect.ActionName);
        Assert.Equal("s1", redirect.RouteValues?["id"]);
        Assert.Equal("admin-9", service.LastAdminId);
    }

    [Fact]
    public async Task RejectStore_HandlesAllResultBranches()
    {
        var (controller, service) = CreateController("admin-2");

        service.NextResult = AdminOperationResult.NotFound;
        Assert.IsType<NotFoundResult>(await controller.RejectStore("s1", "bad"));

        service.NextResult = AdminOperationResult.StoreNotPending;
        var badRequest = Assert.IsType<BadRequestObjectResult>(await controller.RejectStore("s1", "bad"));
        Assert.Equal("Only pending stores can be rejected.", badRequest.Value);

        service.NextResult = AdminOperationResult.RejectionReasonRequired;
        var reqRedirect = Assert.IsType<RedirectToActionResult>(await controller.RejectStore("s1", ""));
        Assert.Equal(nameof(AdminController.StoreDetails), reqRedirect.ActionName);
        Assert.Equal("A rejection reason is required.", controller.TempData["Error"]);

        service.NextResult = AdminOperationResult.ReasonTooLong;
        var longRedirect = Assert.IsType<RedirectToActionResult>(await controller.RejectStore("s1", "long"));
        Assert.Equal(nameof(AdminController.StoreDetails), longRedirect.ActionName);
        Assert.Equal("The rejection reason cannot exceed 1000 characters.", controller.TempData["Error"]);

        service.NextResult = AdminOperationResult.Succeeded;
        var okRedirect = Assert.IsType<RedirectToActionResult>(await controller.RejectStore("s1", "valid reason"));
        Assert.Equal(nameof(AdminController.StoreDetails), okRedirect.ActionName);
        Assert.Equal("s1", okRedirect.RouteValues?["id"]);
        Assert.Equal("valid reason", service.LastReason);
        Assert.Equal("admin-2", service.LastAdminId);
    }

    [Fact]
    public async Task SuspendStore_HandlesAllResultBranches()
    {
        var (controller, service) = CreateController("admin-3");

        service.NextResult = AdminOperationResult.NotFound;
        Assert.IsType<NotFoundResult>(await controller.SuspendStore("s1", "reason"));

        service.NextResult = AdminOperationResult.StoreNotApproved;
        var badRequest = Assert.IsType<BadRequestObjectResult>(await controller.SuspendStore("s1", "reason"));
        Assert.Equal("Only approved stores can be suspended.", badRequest.Value);

        service.NextResult = AdminOperationResult.ReasonTooLong;
        var longRedirect = Assert.IsType<RedirectToActionResult>(await controller.SuspendStore("s1", "long"));
        Assert.Equal(nameof(AdminController.StoreDetails), longRedirect.ActionName);
        Assert.Equal("The reason cannot exceed 1000 characters.", controller.TempData["Error"]);

        service.NextResult = AdminOperationResult.Succeeded;
        var okRedirect = Assert.IsType<RedirectToActionResult>(await controller.SuspendStore("s1", "policy"));
        Assert.Equal(nameof(AdminController.StoreDetails), okRedirect.ActionName);
        Assert.Equal("s1", okRedirect.RouteValues?["id"]);
        Assert.Equal("policy", service.LastReason);
        Assert.Equal("admin-3", service.LastAdminId);
    }

    [Fact]
    public async Task ReapproveStore_HandlesNotFoundNotSuspendedAndSuccess()
    {
        var (controller, service) = CreateController("admin-4");

        service.NextResult = AdminOperationResult.NotFound;
        Assert.IsType<NotFoundResult>(await controller.ReapproveStore("s1"));

        service.NextResult = AdminOperationResult.StoreNotSuspended;
        var badRequest = Assert.IsType<BadRequestObjectResult>(await controller.ReapproveStore("s1"));
        Assert.Equal("Only suspended stores can be reapproved.", badRequest.Value);

        service.NextResult = AdminOperationResult.Succeeded;
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.ReapproveStore("s1"));
        Assert.Equal(nameof(AdminController.StoreDetails), redirect.ActionName);
        Assert.Equal("s1", redirect.RouteValues?["id"]);
        Assert.Equal("admin-4", service.LastAdminId);
    }

    [Fact]
    public async Task CreateCategory_HandlesInvalidModelStateDuplicateAndSuccess()
    {
        var (invalidController, invalidService) = CreateController();
        invalidController.ModelState.AddModelError("Name", "Required");
        var invalidRedirect = Assert.IsType<RedirectToActionResult>(
            await invalidController.CreateCategory(new CategoryViewModel()));
        Assert.Equal(nameof(AdminController.Categories), invalidRedirect.ActionName);
        Assert.Null(invalidService.LastCategoryName);

        var (controller, service) = CreateController();

        service.NextResult = AdminOperationResult.DuplicateCategoryName;
        var dupRedirect = Assert.IsType<RedirectToActionResult>(
            await controller.CreateCategory(new CategoryViewModel { Name = "Drinks" }));
        Assert.Equal(nameof(AdminController.Categories), dupRedirect.ActionName);
        Assert.Equal("That category already exists.", controller.TempData["Error"]);

        service.NextResult = AdminOperationResult.Succeeded;
        var okRedirect = Assert.IsType<RedirectToActionResult>(
            await controller.CreateCategory(new CategoryViewModel { Name = "Desserts" }));
        Assert.Equal(nameof(AdminController.Categories), okRedirect.ActionName);
        Assert.Equal("Desserts", service.LastCategoryName);
        Assert.Equal("Category created.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task EditCategory_HandlesInvalidModelStateNotFoundDuplicateAndSuccess()
    {
        var (invalidController, invalidService) = CreateController();
        invalidController.ModelState.AddModelError("Name", "Required");
        var invalidRedirect = Assert.IsType<RedirectToActionResult>(
            await invalidController.EditCategory(new CategoryViewModel()));
        Assert.Equal(nameof(AdminController.Categories), invalidRedirect.ActionName);
        Assert.Null(invalidService.LastCategoryId);

        var (controller, service) = CreateController();

        service.NextResult = AdminOperationResult.NotFound;
        Assert.IsType<NotFoundResult>(
            await controller.EditCategory(new CategoryViewModel { Id = 4, Name = "Meals" }));

        service.NextResult = AdminOperationResult.DuplicateCategoryName;
        var dupRedirect = Assert.IsType<RedirectToActionResult>(
            await controller.EditCategory(new CategoryViewModel { Id = 4, Name = "Drinks" }));
        Assert.Equal(nameof(AdminController.Categories), dupRedirect.ActionName);
        Assert.Equal("That category name is already in use.", controller.TempData["Error"]);

        service.NextResult = AdminOperationResult.Succeeded;
        var okRedirect = Assert.IsType<RedirectToActionResult>(
            await controller.EditCategory(new CategoryViewModel { Id = 4, Name = "Rice Meals" }));
        Assert.Equal(nameof(AdminController.Categories), okRedirect.ActionName);
        Assert.Equal(4, service.LastCategoryId);
        Assert.Equal("Rice Meals", service.LastCategoryName);
        Assert.Equal("Category updated.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task DeleteCategory_HandlesNotFoundAndSuccess()
    {
        var (controller, service) = CreateController();

        service.NextResult = AdminOperationResult.NotFound;
        Assert.IsType<NotFoundResult>(await controller.DeleteCategory(9));

        service.NextResult = AdminOperationResult.Succeeded;
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.DeleteCategory(9));
        Assert.Equal(nameof(AdminController.Categories), redirect.ActionName);
        Assert.Equal(9, service.LastCategoryId);
        Assert.Equal("Category deleted.", controller.TempData["Success"]);
    }
}