using System.Security.Claims;
using FinalProject.Controllers;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Models.ViewModels;
using FinalProject.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinalProject.Tests;

public class HomeControllerTests
{
    private sealed class FakeHomeService : IHomeService
    {
        public HomeIndexViewModel? IndexViewModel { get; set; } = new();
        public PublicStoreDetailsViewModel? StoreDetailsResult { get; set; }
        public RatingSaveResult NextRatingResult { get; set; } = RatingSaveResult.Saved;
        public StoreApprovalStatus? ApprovalStatusResult { get; set; }

        public string? LastSearch { get; private set; }
        public string[]? LastCategoryFilters { get; private set; }
        public string? LastCategoryMatchMode { get; private set; }
        public string? LastSortBy { get; private set; }
        public string? LastStoreId { get; private set; }
        public string? LastCustomerAccountId { get; private set; }
        public int? LastScore { get; private set; }
        public string? LastComment { get; private set; }

        public Task<StoreApprovalStatus?> GetStoreApprovalStatusAsync(string accountId)
            => Task.FromResult(ApprovalStatusResult);

        public Task<HomeIndexViewModel> GetIndexViewModelAsync(
            string? search,
            IEnumerable<string?> categoryFilters,
            string? categoryMatchMode,
            string? sortBy)
        {
            LastSearch = search;
            LastCategoryFilters = categoryFilters.Where(c => c != null).Select(c => c!).ToArray();
            LastCategoryMatchMode = categoryMatchMode;
            LastSortBy = sortBy;
            return Task.FromResult(IndexViewModel!);
        }

        public Task<PublicStoreDetailsViewModel?> GetStoreDetailsAsync(
            string id,
            string? customerAccountId)
        {
            LastStoreId = id;
            LastCustomerAccountId = customerAccountId;
            return Task.FromResult(StoreDetailsResult);
        }

        public Task<RatingSaveResult> SaveRatingAsync(
            string storeId,
            string customerAccountId,
            int score,
            string? comment)
        {
            LastStoreId = storeId;
            LastCustomerAccountId = customerAccountId;
            LastScore = score;
            LastComment = comment;
            return Task.FromResult(NextRatingResult);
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

    private sealed class TestUserManager : UserManager<Account>
    {
        public Account? CurrentAccount { get; set; }
        public HashSet<string> Roles { get; } = [];

        public TestUserManager()
            : base(
                new StubUserStore(),
                Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
                new PasswordHasher<Account>(),
                [],
                [],
                new UpperInvariantLookupNormalizer(),
                new IdentityErrorDescriber(),
                null!,
                NullLogger<UserManager<Account>>.Instance)
        { }

        public override Task<Account?> GetUserAsync(ClaimsPrincipal principal)
            => Task.FromResult(CurrentAccount);

        public override Task<bool> IsInRoleAsync(Account user, string role)
            => Task.FromResult(Roles.Contains(role));
    }

    private static (HomeController Controller, FakeHomeService Service, TestUserManager UserManager) CreateController(
        bool authenticated = false,
        string? userId = null,
        string queryString = "")
    {
        var service = new FakeHomeService();
        var userManager = new TestUserManager();

        var httpContext = new DefaultHttpContext();
        if (!string.IsNullOrEmpty(queryString))
            httpContext.Request.QueryString = new QueryString(queryString);

        if (authenticated)
        {
            var claims = new List<Claim>();
            if (userId != null)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
                userManager.CurrentAccount = new Account { Id = userId };
            }

            httpContext.User = new ClaimsPrincipal(
                new ClaimsIdentity(claims, authenticationType: "TestAuth"));
        }

        var controller = new HomeController(userManager, service)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new StubTempDataProvider())
        };

        return (controller, service, userManager);
    }

    [Fact]
    public async Task Index_ReturnsEmptyView_WhenUnauthenticated()
    {
        var (controller, service, _) = CreateController(authenticated: false);

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.Null(service.LastSearch);
    }

    [Fact]
    public async Task Index_ReturnsEmptyView_WhenAccountIsNull()
    {
        var (controller, service, userManager) = CreateController(authenticated: true, userId: "u1");
        userManager.CurrentAccount = null;

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.Null(service.LastSearch);
    }

    [Fact]
    public async Task Index_RedirectsToAdmin_WhenUserIsAdmin()
    {
        var (controller, _, userManager) = CreateController(authenticated: true, userId: "admin-1");
        userManager.Roles.Add(AppRoles.Admin);

        var result = await controller.Index();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Admin", redirect.ControllerName);
    }

    [Fact]
    public async Task Index_PassesQueryParametersToHomeService_ForNonAdminUser()
    {
        var (controller, service, _) = CreateController(
            authenticated: true,
            userId: "cust-1",
            queryString: "?search=adobo&categoryFilters=Rice&categoryFilters=Chicken&categoryMatchMode=all&sortBy=price");

        var expectedModel = new HomeIndexViewModel();
        service.IndexViewModel = expectedModel;

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(expectedModel, view.Model);
        Assert.Equal("adobo", service.LastSearch);
        Assert.Equal(["Rice", "Chicken"], service.LastCategoryFilters!);
        Assert.Equal("all", service.LastCategoryMatchMode);
        Assert.Equal("price", service.LastSortBy);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task StoreDetails_ReturnsNotFound_WhenIdIsBlank(string id)
    {
        var (controller, _, _) = CreateController();

        var result = await controller.StoreDetails(id);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task StoreDetails_PassesCustomerId_OnlyForAuthenticatedCustomer()
    {
        var (custController, custService, custUserManager) = CreateController(authenticated: true, userId: "cust-9");
        custUserManager.Roles.Add(AppRoles.Customer);
        custService.StoreDetailsResult = new PublicStoreDetailsViewModel();

        var custView = Assert.IsType<ViewResult>(await custController.StoreDetails("store-1"));
        Assert.Same(custService.StoreDetailsResult, custView.Model);
        Assert.Equal("store-1", custService.LastStoreId);
        Assert.Equal("cust-9", custService.LastCustomerAccountId);

        var (otherController, otherService, _) = CreateController(authenticated: true, userId: "store-owner");
        otherService.StoreDetailsResult = new PublicStoreDetailsViewModel();

        await otherController.StoreDetails("store-1");
        Assert.Null(otherService.LastCustomerAccountId);
    }

    [Fact]
    public async Task StoreDetails_ReturnsNotFound_WhenStoreMissing()
    {
        var (controller, service, _) = CreateController();
        service.StoreDetailsResult = null;

        var result = await controller.StoreDetails("missing-store");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task SaveRating_InvalidModelState_SetsTempDataAndRedirects()
    {
        var (controller, service, _) = CreateController(authenticated: true, userId: "cust-1");
        controller.ModelState.AddModelError("Score", "Out of range");

        var result = await controller.SaveRating("store-5", new StoreRatingViewModel());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(HomeController.StoreDetails), redirect.ActionName);
        Assert.Equal("store-5", redirect.RouteValues?["id"]);
        Assert.Equal(
            "Please provide a valid rating between 1 and 5, with a comment no longer than 1000 characters.",
            controller.TempData["RatingError"]);
        Assert.Null(service.LastStoreId);
    }

    [Fact]
    public async Task SaveRating_ReturnsChallenge_WhenUserIdMissing()
    {
        var (controller, _, _) = CreateController(authenticated: true, userId: null);

        var result = await controller.SaveRating("store-5", new StoreRatingViewModel { Score = 5 });

        Assert.IsType<ChallengeResult>(result);
    }

    [Fact]
    public async Task SaveRating_HandlesStoreNotFoundCustomerNotFoundSaveFailedAndSuccess()
    {
        var (controller, service, _) = CreateController(authenticated: true, userId: "cust-2");
        var model = new StoreRatingViewModel { Score = 4, Comment = "Good!" };

        service.NextRatingResult = RatingSaveResult.StoreNotFound;
        Assert.IsType<NotFoundResult>(await controller.SaveRating("s1", model));

        service.NextRatingResult = RatingSaveResult.CustomerNotFound;
        Assert.IsType<ForbidResult>(await controller.SaveRating("s1", model));

        service.NextRatingResult = RatingSaveResult.SaveFailed;
        var failRedirect = Assert.IsType<RedirectToActionResult>(await controller.SaveRating("s1", model));
        Assert.Equal(nameof(HomeController.StoreDetails), failRedirect.ActionName);
        Assert.Equal("s1", failRedirect.RouteValues?["id"]);
        Assert.Equal("Your rating could not be saved. Please try again.", controller.TempData["RatingError"]);

        controller.TempData.Clear();
        service.NextRatingResult = RatingSaveResult.Saved;
        var okRedirect = Assert.IsType<RedirectToActionResult>(await controller.SaveRating("s1", model));
        Assert.Equal(nameof(HomeController.StoreDetails), okRedirect.ActionName);
        Assert.Equal("s1", okRedirect.RouteValues?["id"]);
        Assert.Equal(4, service.LastScore);
        Assert.Equal("Good!", service.LastComment);
        Assert.False(controller.TempData.ContainsKey("RatingError"));
    }
}