using System.Security.Claims;
using System.Text;
using FinalProject.Controllers;
using FinalProject.Models.Enums;
using FinalProject.Services;
using FinalProject.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FinalProject.Tests;

public class AccountControllerTests
{
    private sealed class FakeAccountService : IAccountService
    {
        public IdentityResult RegisterCustomerResult { get; set; } = IdentityResult.Success;
        public AccountLoginResult LoginResult { get; set; } =
            new(AccountLoginStatus.Succeeded, AccountKind.Customer, null);
        public bool RequestPasswordResetResult { get; set; } = true;
        public IdentityResult ResetPasswordResult { get; set; } = IdentityResult.Success;
        public IdentityResult RegisterStoreResult { get; set; } = IdentityResult.Success;

        public bool LogoutCalled { get; private set; }
        public bool RequestPasswordResetCalled { get; private set; }
        public string? GeneratedResetLink { get; private set; }
        public string? LastResetEmail { get; private set; }
        public string? LastResetToken { get; private set; }
        public string? LastResetPassword { get; private set; }

        public Task<IdentityResult> RegisterCustomerAsync(
            string email,
            string password,
            string displayName)
            => Task.FromResult(RegisterCustomerResult);

        public Task<AccountLoginResult> LoginAsync(
            string email,
            string password,
            bool rememberMe)
            => Task.FromResult(LoginResult);

        public Task<bool> RequestPasswordResetAsync(
            string email,
            Func<string, string> resetLinkFactory)
        {
            RequestPasswordResetCalled = true;
            GeneratedResetLink = resetLinkFactory("encoded-token");
            return Task.FromResult(RequestPasswordResetResult);
        }

        public Task<IdentityResult> ResetPasswordAsync(
            string email,
            string token,
            string newPassword)
        {
            LastResetEmail = email;
            LastResetToken = token;
            LastResetPassword = newPassword;
            return Task.FromResult(ResetPasswordResult);
        }

        public Task LogoutAsync()
        {
            LogoutCalled = true;
            return Task.CompletedTask;
        }

        public Task<IdentityResult> RegisterStoreAsync(
            string email,
            string password,
            string storeName,
            string? description,
            int? stallNumber)
            => Task.FromResult(RegisterStoreResult);
    }

    private sealed class StubTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context)
            => new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private sealed class FakeUrlHelper : IUrlHelper
    {
        public ActionContext ActionContext { get; }
        public string? ActionReturnValue { get; set; } = "https://example.com/Account/ResetPassword?email=a&token=b";
        public UrlActionContext? LastActionContext { get; private set; }

        public FakeUrlHelper(ActionContext actionContext) => ActionContext = actionContext;

        public string? Action(UrlActionContext actionContext)
        {
            LastActionContext = actionContext;
            return ActionReturnValue;
        }

        public string? Content(string? contentPath) => contentPath;
        public bool IsLocalUrl(string? url) =>
            !string.IsNullOrEmpty(url) &&
            url.StartsWith('/') &&
            !url.StartsWith("//") &&
            !url.StartsWith("/\\");

        public string? Link(string? routeName, object? values) => null;
        public string? RouteUrl(UrlRouteContext routeContext) => null;
    }

    private static (AccountController Controller, FakeAccountService Service, FakeUrlHelper UrlHelper)
        CreateController(
            string? publicOrigin = null,
            bool authenticated = false,
            string? role = null)
    {
        var service = new FakeAccountService();
        var configData = new Dictionary<string, string?>();
        if (publicOrigin != null)
            configData["PasswordReset:PublicOrigin"] = publicOrigin;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();

        var httpContext = new DefaultHttpContext();
        if (authenticated)
        {
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "user-1") };
            if (role != null)
                claims.Add(new Claim(ClaimTypes.Role, role));

            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
        }

        var actionContext = new ActionContext(
            httpContext,
            new Microsoft.AspNetCore.Routing.RouteData(),
            new Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor());

        var urlHelper = new FakeUrlHelper(actionContext);

        var controller = new AccountController(service, configuration)
        {
            ControllerContext = new ControllerContext(actionContext),
            TempData = new TempDataDictionary(httpContext, new StubTempDataProvider()),
            Url = urlHelper
        };

        return (controller, service, urlHelper);
    }

    [Fact]
    public async Task Register_Post_ReturnsView_WhenModelInvalidOrServiceFails()
    {
        var (controller, service, _) = CreateController();
        var model = new RegisterViewModel();

        controller.ModelState.AddModelError("Email", "Required");
        var invalidView = Assert.IsType<ViewResult>(await controller.Register(model));
        Assert.Same(model, invalidView.Model);

        controller.ModelState.Clear();
        service.RegisterCustomerResult = IdentityResult.Failed(
            new IdentityError { Description = "Email already exists." });

        var failView = Assert.IsType<ViewResult>(await controller.Register(model));
        Assert.Same(model, failView.Model);
        Assert.Contains(
            controller.ModelState[string.Empty]!.Errors,
            e => e.ErrorMessage == "Email already exists.");
    }

    [Fact]
    public async Task Register_Post_RedirectsHome_WhenSucceeded()
    {
        var (controller, _, _) = CreateController();

        var result = await controller.Register(new RegisterViewModel());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Home", redirect.ControllerName);
    }

    [Fact]
    public void Login_Get_SetsReturnUrlInViewData()
    {
        var (controller, _, _) = CreateController();

        var result = controller.Login("/Store/Details");

        Assert.IsType<ViewResult>(result);
        Assert.Equal("/Store/Details", controller.ViewData["ReturnUrl"]);
    }

    [Theory]
    [InlineData(AccountLoginStatus.InvalidCredentials, "Invalid email address or password.")]
    [InlineData(AccountLoginStatus.LockedOut, "Your account is temporarily locked. Please try again later.")]
    [InlineData(AccountLoginStatus.StoreProfileMissing, "No store profile is associated with this account.")]
    [InlineData(AccountLoginStatus.RoleMissing, "This account does not have an application role.")]
    public async Task Login_Post_AddsExpectedError_WhenLoginFails(
        AccountLoginStatus status,
        string expectedMessage)
    {
        var (controller, service, _) = CreateController();
        service.LoginResult = new AccountLoginResult(status, null, null);
        var model = new LoginViewModel();

        var result = await controller.Login(model);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Same(model, view.Model);
        Assert.Contains(
            controller.ModelState[string.Empty]!.Errors,
            e => e.ErrorMessage == expectedMessage);
    }

    [Fact]
    public async Task Login_Post_RedirectsAdminStoreAndCustomer_RespectingReturnUrlRules()
    {
        // Admin with local returnUrl -> LocalRedirect
        var (adminCtrl, adminSvc, _) = CreateController();
        adminSvc.LoginResult = new AccountLoginResult(
            AccountLoginStatus.Succeeded,
            AccountKind.Admin,
            null);
        var adminLocal = Assert.IsType<LocalRedirectResult>(
            await adminCtrl.Login(new LoginViewModel(), "/Admin/Pending"));
        Assert.Equal("/Admin/Pending", adminLocal.Url);

        // Admin with external returnUrl -> Admin/Index
        var adminDefault = Assert.IsType<RedirectToActionResult>(
            await adminCtrl.Login(new LoginViewModel(), "https://evil.example"));
        Assert.Equal("Admin", adminDefault.ControllerName);
        Assert.Equal("Index", adminDefault.ActionName);

        // Approved store with local returnUrl -> LocalRedirect
        var (storeCtrl, storeSvc, _) = CreateController();
        storeSvc.LoginResult = new AccountLoginResult(
            AccountLoginStatus.Succeeded,
            AccountKind.Store,
            StoreApprovalStatus.Approved);
        var storeLocal = Assert.IsType<LocalRedirectResult>(
            await storeCtrl.Login(new LoginViewModel(), "/Store/Menu"));
        Assert.Equal("/Store/Menu", storeLocal.Url);

        // Pending store with local returnUrl -> still forced to Store/Index
        storeSvc.LoginResult = new AccountLoginResult(
            AccountLoginStatus.Succeeded,
            AccountKind.Store,
            StoreApprovalStatus.Pending);
        var pendingStore = Assert.IsType<RedirectToActionResult>(
            await storeCtrl.Login(new LoginViewModel(), "/Store/Menu"));
        Assert.Equal("Store", pendingStore.ControllerName);
        Assert.Equal("Index", pendingStore.ActionName);

        // Customer with no returnUrl -> Home/Index
        var (custCtrl, custSvc, _) = CreateController();
        custSvc.LoginResult = new AccountLoginResult(
            AccountLoginStatus.Succeeded,
            AccountKind.Customer,
            null);
        var custDefault = Assert.IsType<RedirectToActionResult>(
            await custCtrl.Login(new LoginViewModel()));
        Assert.Equal("Home", custDefault.ControllerName);
        Assert.Equal("Index", custDefault.ActionName);
    }

    [Fact]
    public async Task ForgotPassword_Post_CallsServiceOnlyWithHttpsOrigin_AndSetsTempData()
    {
        // HTTP origin should NOT call RequestPasswordResetAsync
        var (httpCtrl, httpSvc, _) = CreateController(publicOrigin: "http://example.com");
        var httpRedirect = Assert.IsType<RedirectToActionResult>(
            await httpCtrl.ForgotPassword(new ForgotPasswordViewModel { Email = "u@pup.edu.ph" }));
        Assert.Equal(nameof(AccountController.Login), httpRedirect.ActionName);
        Assert.False(httpSvc.RequestPasswordResetCalled);
        Assert.Equal(
            "Password reset instructions sent successfully.",
            httpCtrl.TempData["PasswordResetMessage"]);

        // HTTPS origin SHOULD call RequestPasswordResetAsync and build absolute URL
        var (httpsCtrl, httpsSvc, urlHelper) = CreateController(publicOrigin: "https://lagoon.example.com");
        var httpsRedirect = Assert.IsType<RedirectToActionResult>(
            await httpsCtrl.ForgotPassword(new ForgotPasswordViewModel { Email = "u@pup.edu.ph" }));
        Assert.Equal(nameof(AccountController.Login), httpsRedirect.ActionName);
        Assert.True(httpsSvc.RequestPasswordResetCalled);
        Assert.Equal("https", urlHelper.LastActionContext?.Protocol);
        Assert.Equal("lagoon.example.com", urlHelper.LastActionContext?.Host);
    }

    [Fact]
    public void ResetPassword_Get_ValidatesEmailAndToken()
    {
        var (controller, _, _) = CreateController();

        var invalid = Assert.IsType<ViewResult>(controller.ResetPassword("", "tok"));
        Assert.IsType<ResetPasswordViewModel>(invalid.Model);
        Assert.Contains(
            controller.ModelState[string.Empty]!.Errors,
            e => e.ErrorMessage == "The password reset link is invalid or has expired.");

        controller.ModelState.Clear();
        var valid = Assert.IsType<ViewResult>(controller.ResetPassword("u@pup.edu.ph", "tok123"));
        var vm = Assert.IsType<ResetPasswordViewModel>(valid.Model);
        Assert.Equal("u@pup.edu.ph", vm.Email);
        Assert.Equal("tok123", vm.Token);
    }

    [Fact]
    public async Task ResetPassword_Post_HandlesBadBase64InvalidTokenAndSuccess()
    {
        var (controller, service, _) = CreateController();

        // Malformed base64url token
        var badTokenModel = new ResetPasswordViewModel
        {
            Email = "u@pup.edu.ph",
            Token = "%%%not-base64%%%",
            Password = "NewPassword1!"
        };
        var badTokenView = Assert.IsType<ViewResult>(await controller.ResetPassword(badTokenModel));
        Assert.Same(badTokenModel, badTokenView.Model);
        Assert.Contains(
            controller.ModelState[string.Empty]!.Errors,
            e => e.ErrorMessage == "The password reset link is invalid or has expired.");

        // Service returns InvalidToken
        controller.ModelState.Clear();
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes("raw-reset-token"));
        var validModel = new ResetPasswordViewModel
        {
            Email = "u@pup.edu.ph",
            Token = encoded,
            Password = "NewPassword1!"
        };
        service.ResetPasswordResult = IdentityResult.Failed(
            new IdentityError { Code = "InvalidToken", Description = "bad" });

        await controller.ResetPassword(validModel);
        Assert.Equal("raw-reset-token", service.LastResetToken);
        Assert.Contains(
            controller.ModelState[string.Empty]!.Errors,
            e => e.ErrorMessage == "The password reset link is invalid or has expired.");

        // Success
        controller.ModelState.Clear();
        service.ResetPasswordResult = IdentityResult.Success;
        var redirect = Assert.IsType<RedirectToActionResult>(await controller.ResetPassword(validModel));
        Assert.Equal(nameof(AccountController.Login), redirect.ActionName);
        Assert.Equal(
            "Your password has been reset. You can now sign in.",
            controller.TempData["PasswordResetMessage"]);
    }

    [Fact]
    public async Task Logout_CallsServiceAndRedirectsHome()
    {
        var (controller, service, _) = CreateController();

        var result = await controller.Logout();

        Assert.True(service.LogoutCalled);
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Home", redirect.ControllerName);
        Assert.Equal("Index", redirect.ActionName);
    }

    [Fact]
    public async Task RegisterStore_RedirectsAuthenticatedUsers_AndCreatesStoreWhenAnonymous()
    {
        var (storeUserCtrl, _, _) = CreateController(authenticated: true, role: AppRoles.Store);
        var storeGet = Assert.IsType<RedirectToActionResult>(storeUserCtrl.RegisterStore());
        Assert.Equal("Store", storeGet.ControllerName);

        var (custUserCtrl, _, _) = CreateController(authenticated: true, role: "Customer");
        var custPost = Assert.IsType<RedirectToActionResult>(
            await custUserCtrl.RegisterStore(new StoreRegisterViewModel()));
        Assert.Equal("Home", custPost.ControllerName);

        var (anonCtrl, anonSvc, _) = CreateController(authenticated: false);
        Assert.IsType<ViewResult>(anonCtrl.RegisterStore());

        anonSvc.RegisterStoreResult = IdentityResult.Success;
        var okRedirect = Assert.IsType<RedirectToActionResult>(
            await anonCtrl.RegisterStore(new StoreRegisterViewModel()));
        Assert.Equal("Store", okRedirect.ControllerName);
        Assert.Equal("Index", okRedirect.ActionName);
    }
}