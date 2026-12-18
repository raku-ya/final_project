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

namespace FinalProject.Tests;

[TestFixture]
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

    [Test]
    public async Task Register_Post_ReturnsView_WhenModelInvalidOrServiceFails()
    {
        var (controller, service, _) = CreateController();
        var model = new RegisterViewModel();

        controller.ModelState.AddModelError("Email", "Required");
        var invalidResult = await controller.Register(model);
        Assert.That(invalidResult, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)invalidResult).Model, Is.SameAs(model));

        controller.ModelState.Clear();
        service.RegisterCustomerResult = IdentityResult.Failed(
            new IdentityError { Description = "Email already exists." });

        var failResult = await controller.Register(model);
        Assert.That(failResult, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)failResult).Model, Is.SameAs(model));
        Assert.That(
            controller.ModelState[string.Empty]!.Errors.Any(e => e.ErrorMessage == "Email already exists."),
            Is.True);
    }

    [Test]
    public async Task Register_Post_RedirectsHome_WhenSucceeded()
    {
        var (controller, _, _) = CreateController();

        var result = await controller.Register(new RegisterViewModel());

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        var redirect = (RedirectToActionResult)result;
        Assert.That(redirect.ActionName, Is.EqualTo("Index"));
        Assert.That(redirect.ControllerName, Is.EqualTo("Home"));
    }

    [Test]
    public void Login_Get_SetsReturnUrlInViewData()
    {
        var (controller, _, _) = CreateController();

        var result = controller.Login("/Store/Details");

        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(controller.ViewData["ReturnUrl"], Is.EqualTo("/Store/Details"));
    }

    [TestCase(AccountLoginStatus.InvalidCredentials, "Invalid email address or password.")]
    [TestCase(AccountLoginStatus.LockedOut, "Your account is temporarily locked. Please try again later.")]
    [TestCase(AccountLoginStatus.StoreProfileMissing, "No store profile is associated with this account.")]
    [TestCase(AccountLoginStatus.RoleMissing, "This account does not have an application role.")]
    public async Task Login_Post_AddsExpectedError_WhenLoginFails(
        AccountLoginStatus status,
        string expectedMessage)
    {
        var (controller, service, _) = CreateController();
        service.LoginResult = new AccountLoginResult(status, null, null);
        var model = new LoginViewModel();

        var result = await controller.Login(model);

        Assert.That(result, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.SameAs(model));
        Assert.That(
            controller.ModelState[string.Empty]!.Errors.Any(e => e.ErrorMessage == expectedMessage),
            Is.True);
    }

    [Test]
    public async Task Login_Post_RedirectsAdminStoreAndCustomer_RespectingReturnUrlRules()
    {
        // Admin with local returnUrl -> LocalRedirect
        var (adminCtrl, adminSvc, _) = CreateController();
        adminSvc.LoginResult = new AccountLoginResult(
            AccountLoginStatus.Succeeded,
            AccountKind.Admin,
            null);
        var adminLocalResult = await adminCtrl.Login(new LoginViewModel(), "/Admin/Pending");
        Assert.That(adminLocalResult, Is.InstanceOf<LocalRedirectResult>());
        Assert.That(((LocalRedirectResult)adminLocalResult).Url, Is.EqualTo("/Admin/Pending"));

        // Admin with external returnUrl -> Admin/Index
        var adminDefaultResult = await adminCtrl.Login(new LoginViewModel(), "https://evil.example");
        Assert.That(adminDefaultResult, Is.InstanceOf<RedirectToActionResult>());
        var adminDefault = (RedirectToActionResult)adminDefaultResult;
        Assert.That(adminDefault.ControllerName, Is.EqualTo("Admin"));
        Assert.That(adminDefault.ActionName, Is.EqualTo("Index"));

        // Approved store with local returnUrl -> LocalRedirect
        var (storeCtrl, storeSvc, _) = CreateController();
        storeSvc.LoginResult = new AccountLoginResult(
            AccountLoginStatus.Succeeded,
            AccountKind.Store,
            StoreApprovalStatus.Approved);
        var storeLocalResult = await storeCtrl.Login(new LoginViewModel(), "/Store/Menu");
        Assert.That(storeLocalResult, Is.InstanceOf<LocalRedirectResult>());
        Assert.That(((LocalRedirectResult)storeLocalResult).Url, Is.EqualTo("/Store/Menu"));

        // Pending store with local returnUrl -> still forced to Store/Index
        storeSvc.LoginResult = new AccountLoginResult(
            AccountLoginStatus.Succeeded,
            AccountKind.Store,
            StoreApprovalStatus.Pending);
        var pendingStoreResult = await storeCtrl.Login(new LoginViewModel(), "/Store/Menu");
        Assert.That(pendingStoreResult, Is.InstanceOf<RedirectToActionResult>());
        var pendingStore = (RedirectToActionResult)pendingStoreResult;
        Assert.That(pendingStore.ControllerName, Is.EqualTo("Store"));
        Assert.That(pendingStore.ActionName, Is.EqualTo("Index"));

        // Customer with no returnUrl -> Home/Index
        var (custCtrl, custSvc, _) = CreateController();
        custSvc.LoginResult = new AccountLoginResult(
            AccountLoginStatus.Succeeded,
            AccountKind.Customer,
            null);
        var custDefaultResult = await custCtrl.Login(new LoginViewModel());
        Assert.That(custDefaultResult, Is.InstanceOf<RedirectToActionResult>());
        var custDefault = (RedirectToActionResult)custDefaultResult;
        Assert.That(custDefault.ControllerName, Is.EqualTo("Home"));
        Assert.That(custDefault.ActionName, Is.EqualTo("Index"));
    }

    [Test]
    public async Task ForgotPassword_Post_CallsServiceOnlyWithHttpsOrigin_AndSetsTempData()
    {
        // HTTP origin should NOT call RequestPasswordResetAsync
        var (httpCtrl, httpSvc, _) = CreateController(publicOrigin: "http://example.com");
        var httpResult = await httpCtrl.ForgotPassword(new ForgotPasswordViewModel { Email = "u@pup.edu.ph" });
        Assert.That(httpResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)httpResult).ActionName, Is.EqualTo(nameof(AccountController.Login)));
        Assert.That(httpSvc.RequestPasswordResetCalled, Is.False);
        Assert.That(
            httpCtrl.TempData["PasswordResetMessage"],
            Is.EqualTo("Password reset instructions sent successfully."));

        // HTTPS origin SHOULD call RequestPasswordResetAsync and build absolute URL
        var (httpsCtrl, httpsSvc, urlHelper) = CreateController(publicOrigin: "https://lagoon.example.com");
        var httpsResult = await httpsCtrl.ForgotPassword(new ForgotPasswordViewModel { Email = "u@pup.edu.ph" });
        Assert.That(httpsResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)httpsResult).ActionName, Is.EqualTo(nameof(AccountController.Login)));
        Assert.That(httpsSvc.RequestPasswordResetCalled, Is.True);
        Assert.That(urlHelper.LastActionContext?.Protocol, Is.EqualTo("https"));
        Assert.That(urlHelper.LastActionContext?.Host, Is.EqualTo("lagoon.example.com"));
    }

    [Test]
    public void ResetPassword_Get_ValidatesEmailAndToken()
    {
        var (controller, _, _) = CreateController();

        var invalidResult = controller.ResetPassword("", "tok");
        Assert.That(invalidResult, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)invalidResult).Model, Is.InstanceOf<ResetPasswordViewModel>());
        Assert.That(
            controller.ModelState[string.Empty]!.Errors.Any(
                e => e.ErrorMessage == "The password reset link is invalid or has expired."),
            Is.True);

        controller.ModelState.Clear();
        var validResult = controller.ResetPassword("u@pup.edu.ph", "tok123");
        Assert.That(validResult, Is.InstanceOf<ViewResult>());
        var validView = (ViewResult)validResult;
        Assert.That(validView.Model, Is.InstanceOf<ResetPasswordViewModel>());
        var vm = (ResetPasswordViewModel)validView.Model!;
        Assert.That(vm.Email, Is.EqualTo("u@pup.edu.ph"));
        Assert.That(vm.Token, Is.EqualTo("tok123"));
    }

    [Test]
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
        var badTokenResult = await controller.ResetPassword(badTokenModel);
        Assert.That(badTokenResult, Is.InstanceOf<ViewResult>());
        Assert.That(((ViewResult)badTokenResult).Model, Is.SameAs(badTokenModel));
        Assert.That(
            controller.ModelState[string.Empty]!.Errors.Any(
                e => e.ErrorMessage == "The password reset link is invalid or has expired."),
            Is.True);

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
        Assert.That(service.LastResetToken, Is.EqualTo("raw-reset-token"));
        Assert.That(
            controller.ModelState[string.Empty]!.Errors.Any(
                e => e.ErrorMessage == "The password reset link is invalid or has expired."),
            Is.True);

        // Success
        controller.ModelState.Clear();
        service.ResetPasswordResult = IdentityResult.Success;
        var redirectResult = await controller.ResetPassword(validModel);
        Assert.That(redirectResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)redirectResult).ActionName, Is.EqualTo(nameof(AccountController.Login)));
        Assert.That(
            controller.TempData["PasswordResetMessage"],
            Is.EqualTo("Your password has been reset. You can now sign in."));
    }

    [Test]
    public async Task Logout_CallsServiceAndRedirectsHome()
    {
        var (controller, service, _) = CreateController();

        var result = await controller.Logout();

        Assert.That(service.LogoutCalled, Is.True);
        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        var redirect = (RedirectToActionResult)result;
        Assert.That(redirect.ControllerName, Is.EqualTo("Home"));
        Assert.That(redirect.ActionName, Is.EqualTo("Index"));
    }

    [Test]
    public async Task RegisterStore_RedirectsAuthenticatedUsers_AndCreatesStoreWhenAnonymous()
    {
        var (storeUserCtrl, _, _) = CreateController(authenticated: true, role: AppRoles.Store);
        var storeGetResult = storeUserCtrl.RegisterStore();
        Assert.That(storeGetResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)storeGetResult).ControllerName, Is.EqualTo("Store"));

        var (custUserCtrl, _, _) = CreateController(authenticated: true, role: AppRoles.Customer);
        var custPostResult = await custUserCtrl.RegisterStore(new StoreRegisterViewModel());
        Assert.That(custPostResult, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(((RedirectToActionResult)custPostResult).ControllerName, Is.EqualTo("Home"));

        var (anonCtrl, anonSvc, _) = CreateController(authenticated: false);
        Assert.That(anonCtrl.RegisterStore(), Is.InstanceOf<ViewResult>());

        anonSvc.RegisterStoreResult = IdentityResult.Success;
        var okRedirectResult = await anonCtrl.RegisterStore(new StoreRegisterViewModel());
        Assert.That(okRedirectResult, Is.InstanceOf<RedirectToActionResult>());
        var okRedirect = (RedirectToActionResult)okRedirectResult;
        Assert.That(okRedirect.ControllerName, Is.EqualTo("Store"));
        Assert.That(okRedirect.ActionName, Is.EqualTo("Index"));
    }
}