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

namespace FinalProject.Tests;

[TestFixture]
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

    [Test]
    public async Task Index_ReturnsEmptyView_WhenUnauthenticated()
    {
        var (controller, service, _) = CreateController(authenticated: false);

        var result = await controller.Index();

        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.Null);
        Assert.That(service.LastSearch, Is.Null);
    }

    [Test]
    public async Task Index_ReturnsEmptyView_WhenAccountIsNull()
    {
        var (controller, service, userManager) = CreateController(authenticated: true, userId: "u1");
        userManager.CurrentAccount = null;

        var result = await controller.Index();

        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.Null);
        Assert.That(service.LastSearch, Is.Null);
    }

    [Test]
    public async Task Index_RedirectsToAdmin_WhenUserIsAdmin()
    {
        var (controller, _, userManager) = CreateController(authenticated: true, userId: "admin-1");
        userManager.Roles.Add(AppRoles.Admin);

        var result = await controller.Index();

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        var redirect = (RedirectToActionResult)result;
        Assert.That(redirect.ActionName, Is.EqualTo("Index"));
        Assert.That(redirect.ControllerName, Is.EqualTo("Admin"));
    }

    [Test]
    public async Task Index_PassesQueryParametersToHomeService_ForNonAdminUser()
    {
        var (controller, service, _) = CreateController(
            authenticated: true,
            userId: "cust-1",
            queryString: "?search=adobo&categoryFilters=Rice&categoryFilters=Chicken&categoryMatchMode=all&sortBy=price");

        var expectedModel = new HomeIndexViewModel();
        service.IndexViewModel = expectedModel;

        var result = await controller.Index();

        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.SameAs(expectedModel));
        Assert.That(service.LastSearch, Is.EqualTo("adobo"));
        Assert.That(service.LastCategoryFilters, Is.EqualTo(new[] { "Rice", "Chicken" }));
        Assert.That(service.LastCategoryMatchMode, Is.EqualTo("all"));
        Assert.That(service.LastSortBy, Is.EqualTo("price"));
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task StoreDetails_ReturnsNotFound_WhenIdIsBlank(string id)
    {
        var (controller, _, _) = CreateController();

        var result = await controller.StoreDetails(id);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task StoreDetails_PassesCustomerId_OnlyForAuthenticatedCustomer()
    {
        var (custController, custService, custUserManager) = CreateController(authenticated: true, userId: "cust-9");
        custUserManager.Roles.Add(AppRoles.Customer);
        custService.StoreDetailsResult = new PublicStoreDetailsViewModel();

        var custResult = await custController.StoreDetails("store-1");
        Assert.That(custResult, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)custResult).Model, Is.SameAs(custService.StoreDetailsResult));
        Assert.That(custService.LastStoreId, Is.EqualTo("store-1"));
        Assert.That(custService.LastCustomerAccountId, Is.EqualTo("cust-9"));

        var (otherController, otherService, _) = CreateController(authenticated: true, userId: "store-owner");
        otherService.StoreDetailsResult = new PublicStoreDetailsViewModel();

        await otherController.StoreDetails("store-1");
        Assert.That(otherService.LastCustomerAccountId, Is.Null);
    }

    [Test]
    public async Task StoreDetails_ReturnsNotFound_WhenStoreMissing()
    {
        var (controller, service, _) = CreateController();
        service.StoreDetailsResult = null;

        var result = await controller.StoreDetails("missing-store");

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task SaveRating_InvalidModelState_SetsTempDataAndRedirects()
    {
        var (controller, service, _) = CreateController(authenticated: true, userId: "cust-1");
        controller.ModelState.AddModelError("Score", "Out of range");

        var result = await controller.SaveRating("store-5", new StoreRatingViewModel());

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        var redirect = (RedirectToActionResult)result;
        Assert.That(redirect.ActionName, Is.EqualTo(nameof(HomeController.StoreDetails)));
        Assert.That(redirect.RouteValues?["id"], Is.EqualTo("store-5"));
        Assert.That(
            controller.TempData["RatingError"],
            Is.EqualTo("Please provide a valid rating between 1 and 5, with a comment no longer than 1000 characters."));
        Assert.That(service.LastStoreId, Is.Null);
    }

    [Test]
    public async Task SaveRating_ReturnsChallenge_WhenUserIdMissing()
    {
        var (controller, _, _) = CreateController(authenticated: true, userId: null);

        var result = await controller.SaveRating("store-5", new StoreRatingViewModel { Score = 5 });

        Assert.That(result, Is.InstanceOf<ChallengeResult>());
    }

    [Test]
    public async Task SaveRating_HandlesStoreNotFoundCustomerNotFoundSaveFailedAndSuccess()
    {
        var (controller, service, _) = CreateController(authenticated: true, userId: "cust-2");
        var model = new StoreRatingViewModel { Score = 4, Comment = "Good!" };

        service.NextRatingResult = RatingSaveResult.StoreNotFound;
        Assert.That(await controller.SaveRating("s1", model), Is.InstanceOf<NotFoundResult>());

        service.NextRatingResult = RatingSaveResult.CustomerNotFound;
        Assert.That(await controller.SaveRating("s1", model), Is.InstanceOf<ForbidResult>());

        service.NextRatingResult = RatingSaveResult.SaveFailed;
        var failResult = await controller.SaveRating("s1", model);
        Assert.That(failResult, Is.InstanceOf<RedirectToActionResult>());
        var failRedirect = (RedirectToActionResult)failResult;
        Assert.That(failRedirect.ActionName, Is.EqualTo(nameof(HomeController.StoreDetails)));
        Assert.That(failRedirect.RouteValues?["id"], Is.EqualTo("s1"));
        Assert.That(controller.TempData["RatingError"], Is.EqualTo("Your rating could not be saved. Please try again."));

        controller.TempData.Clear();
        service.NextRatingResult = RatingSaveResult.Saved;
        var okResult = await controller.SaveRating("s1", model);
        Assert.That(okResult, Is.InstanceOf<RedirectToActionResult>());
        var okRedirect = (RedirectToActionResult)okResult;
        Assert.That(okRedirect.ActionName, Is.EqualTo(nameof(HomeController.StoreDetails)));
        Assert.That(okRedirect.RouteValues?["id"], Is.EqualTo("s1"));
        Assert.That(service.LastScore, Is.EqualTo(4));
        Assert.That(service.LastComment, Is.EqualTo("Good!"));
        Assert.That(controller.TempData.ContainsKey("RatingError"), Is.False);
    }
}