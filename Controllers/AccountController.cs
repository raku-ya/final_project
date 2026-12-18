using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using System.Text;
using System;
using FinalProject.Models.Enums;
using FinalProject.Services;
using FinalProject.ViewModels;

namespace FinalProject.Controllers
{
    public class AccountController : Controller
    {
        private readonly IAccountService _accountService;
        private readonly IConfiguration _configuration;

        public AccountController(
            IAccountService accountService,
            IConfiguration configuration)
        {
            _accountService = accountService;
            _configuration = configuration;
        }

        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var result = await _accountService.RegisterCustomerAsync(
                model.Email,
                model.Password,
                model.DisplayName);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);

                return View(model);
            }

            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(
            LoginViewModel model,
            string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;

            if (!ModelState.IsValid)
                return View(model);

            var result = await _accountService.LoginAsync(
                model.Email,
                model.Password,
                model.RememberMe);

            if (result.Status != AccountLoginStatus.Succeeded)
            {
                var errorMessage = result.Status switch
                {
                    AccountLoginStatus.InvalidCredentials =>
                        "Invalid email address or password.",
                    AccountLoginStatus.LockedOut =>
                        "Your account is temporarily locked. Please try again later.",
                    AccountLoginStatus.StoreProfileMissing =>
                        "No store profile is associated with this account.",
                    AccountLoginStatus.RoleMissing =>
                        "This account does not have an application role.",
                    _ => throw new InvalidOperationException(
                        "Account service returned an unsupported login result.")
                };

                ModelState.AddModelError(string.Empty, errorMessage);
                return View(model);
            }

            if (result.AccountKind == AccountKind.Admin)
            {
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return LocalRedirect(returnUrl);

                return RedirectToAction("Index", "Admin");
            }

            if (result.AccountKind == AccountKind.Store)
            {
                if (result.StoreApprovalStatus == StoreApprovalStatus.Approved &&
                    !string.IsNullOrEmpty(returnUrl) &&
                    Url.IsLocalUrl(returnUrl))
                {
                    return LocalRedirect(returnUrl);
                }

                return RedirectToAction("Index", "Store");
            }

            if (result.AccountKind == AccountKind.Customer)
            {
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return LocalRedirect(returnUrl);

                return RedirectToAction("Index", "Home");
            }

            throw new InvalidOperationException(
                "Account service returned a successful login without an account kind.");
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(
            ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var emailDeliveryAvailable = false;
            var configuredOrigin = _configuration["PasswordReset:PublicOrigin"];

            if (Uri.TryCreate(
                    configuredOrigin,
                    UriKind.Absolute,
                    out var publicOrigin) &&
                publicOrigin.Scheme == Uri.UriSchemeHttps)
            {
                emailDeliveryAvailable =
                    await _accountService.RequestPasswordResetAsync(
                        model.Email,
                        token => Url.Action(
                            nameof(ResetPassword),
                            "Account",
                            new { email = model.Email, token },
                            protocol: publicOrigin.Scheme,
                            host: publicOrigin.Authority) ??
                        throw new InvalidOperationException(
                            "Could not create a password reset link."));
            }

            var message =
                "Password reset instructions sent successfully.";

            TempData["PasswordResetMessage"] = message;

            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ResetPassword(string? email, string? token)
        {
            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(token))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "The password reset link is invalid or has expired.");
                return View(new ResetPasswordViewModel());
            }

            return View(new ResetPasswordViewModel
            {
                Email = email,
                Token = token
            });
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(
            ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            string token;

            try
            {
                token = Encoding.UTF8.GetString(
                    WebEncoders.Base64UrlDecode(model.Token));
            }
            catch (FormatException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "The password reset link is invalid or has expired.");
                return View(model);
            }

            var result = await _accountService.ResetPasswordAsync(
                model.Email,
                token,
                model.Password);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        error.Code == "InvalidToken"
                            ? "The password reset link is invalid or has expired."
                            : error.Description);
                }

                return View(model);
            }

            TempData["PasswordResetMessage"] =
                "Your password has been reset. You can now sign in.";
            return RedirectToAction(nameof(Login));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _accountService.LogoutAsync();
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult RegisterStore()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", User.IsInRole(AppRoles.Store) ? "Store" : "Home");

            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegisterStore(StoreRegisterViewModel model)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", User.IsInRole(AppRoles.Store) ? "Store" : "Home");

            if (!ModelState.IsValid)
                return View(model);

            var result = await _accountService.RegisterStoreAsync(
                model.Email,
                model.Password,
                model.StoreName,
                model.Description,
                model.StallNumber);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);

                return View(model);
            }

            return RedirectToAction("Index", "Store");
        }
    }
}