using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using System.Text;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using Microsoft.AspNetCore.Identity.UI.Services;
using System.Text.Encodings.Web;

namespace FinalProject.Services
{
    public class AccountService : IAccountService
    {
        private readonly UserManager<Account> _userManager;
        private readonly SignInManager<Account> _signInManager;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<AccountService> _logger;
        private readonly IEmailSender? _emailSender;

        public AccountService(
            UserManager<Account> userManager,
            SignInManager<Account> signInManager,
            ApplicationDbContext context,
            ILogger<AccountService> logger,
            IEmailSender? emailSender = null)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _context = context;
            _logger = logger;
            _emailSender = emailSender;
        }

        public Task<IdentityResult> RegisterCustomerAsync(
            string email,
            string password,
            string displayName)
        {
            var trimmedDisplayName = displayName.Trim();

            return RegisterAccountAsync(
                email,
                password,
                AppRoles.Customer,
                accountId => _context.Customers.Add(new Customer
                {
                    AccountId = accountId,
                    DisplayName = trimmedDisplayName
                }),
                "Registration could not be completed. Please try again.");
        }

        public Task<IdentityResult> RegisterStoreAsync(
            string email,
            string password,
            string storeName,
            string? description,
            int? stallNumber)
        {
            var trimmedStoreName = storeName.Trim();
            var trimmedDescription = description?.Trim();

            return RegisterAccountAsync(
                email,
                password,
                AppRoles.Store,
                accountId =>
                {
                    _context.Stores.Add(new Store
                    {
                        AccountId = accountId,
                        Name = trimmedStoreName,
                        Description = trimmedDescription,
                        StallNumber = stallNumber,
                        ApprovalStatus = StoreApprovalStatus.Pending
                    });

                    _context.StoreHours.AddRange(
                        Enum.GetValues<DayOfWeek>().Select(day => new StoreHour
                        {
                            StoreId = accountId,
                            DayOfWeek = day,
                            IsClosed = true
                        }));
                },
                "Store registration failed. Please try again.");
        }

        public async Task<AccountLoginResult> LoginAsync(
            string email,
            string password,
            bool rememberMe)
        {
            var account = await _userManager.FindByEmailAsync(email.Trim());

            if (account == null)
                return new AccountLoginResult(AccountLoginStatus.InvalidCredentials);

            var signInResult = await _signInManager.PasswordSignInAsync(
                account,
                password,
                rememberMe,
                lockoutOnFailure: true);

            if (signInResult.IsLockedOut)
                return new AccountLoginResult(AccountLoginStatus.LockedOut);

            if (!signInResult.Succeeded)
                return new AccountLoginResult(AccountLoginStatus.InvalidCredentials);

            if (await _userManager.IsInRoleAsync(account, AppRoles.Admin))
            {
                return new AccountLoginResult(
                    AccountLoginStatus.Succeeded,
                    AccountKind.Admin);
            }

            if (await _userManager.IsInRoleAsync(account, AppRoles.Store))
            {
                var store = await _context.Stores
                    .FirstOrDefaultAsync(s => s.AccountId == account.Id);

                if (store == null)
                {
                    await _signInManager.SignOutAsync();
                    return new AccountLoginResult(AccountLoginStatus.StoreProfileMissing);
                }

                return new AccountLoginResult(
                    AccountLoginStatus.Succeeded,
                    AccountKind.Store,
                    store.ApprovalStatus);
            }

            if (await _userManager.IsInRoleAsync(account, AppRoles.Customer))
            {
                return new AccountLoginResult(
                    AccountLoginStatus.Succeeded,
                    AccountKind.Customer);
            }

            await _signInManager.SignOutAsync();
            return new AccountLoginResult(AccountLoginStatus.RoleMissing);
        }

        public Task LogoutAsync()
        {
            return _signInManager.SignOutAsync();
        }

        public async Task<bool> RequestPasswordResetAsync(
            string email,
            Func<string, string> createResetLink)
        {
            if (_emailSender == null)
            {
                _logger.LogInformation(
                    "Password reset requested while email delivery is not configured.");
                return false;
            }

            var account = await _userManager.FindByEmailAsync(email.Trim());

            if (account == null || string.IsNullOrWhiteSpace(account.Email))
                return true;

            var token = await _userManager.GeneratePasswordResetTokenAsync(account);
            var encodedToken = WebEncoders.Base64UrlEncode(
                Encoding.UTF8.GetBytes(token));
            var resetLink = createResetLink(encodedToken);
            var message =
                "<p>Use the link below to reset your password:</p>" +
                $"<p><a href=\"{HtmlEncoder.Default.Encode(resetLink)}\">Reset your password</a></p>" +
                "<p>If you did not request this, you can ignore this email.</p>";

            await _emailSender.SendEmailAsync(
                account.Email,
                "Reset your password",
                message);
            return true;
        }

        public async Task<IdentityResult> ResetPasswordAsync(
            string email,
            string token,
            string newPassword)
        {
            var account = await _userManager.FindByEmailAsync(email.Trim());

            if (account == null)
            {
                return IdentityResult.Failed(new IdentityError
                {
                    Code = "InvalidToken",
                    Description = "The password reset link is invalid or has expired."
                });
            }

            return await _userManager.ResetPasswordAsync(
                account,
                token,
                newPassword);
        }

        private async Task<IdentityResult> RegisterAccountAsync(
            string email,
            string password,
            string role,
            Action<string> addProfile,
            string databaseFailureMessage)
        {
            var normalizedEmail = email.Trim();
            var account = new Account
            {
                UserName = normalizedEmail,
                Email = normalizedEmail,
                CreatedAt = DateTime.UtcNow
            };

            var createResult = await _userManager.CreateAsync(account, password);

            if (!createResult.Succeeded)
                return createResult;

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var roleResult = await _userManager.AddToRoleAsync(account, role);

                if (!roleResult.Succeeded)
                {
                    await transaction.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    await DeleteAccountAsync(account, role);
                    return roleResult;
                }

                addProfile(account.Id);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (DbUpdateException exception)
            {
                await transaction.RollbackAsync();
                _context.ChangeTracker.Clear();
                await DeleteAccountAsync(account, role);

                _logger.LogError(
                    exception,
                    "Database failure while registering an account with the {Role} role.",
                    role);

                return IdentityResult.Failed(new IdentityError
                {
                    Description = databaseFailureMessage
                });
            }

            await _signInManager.SignInAsync(account, isPersistent: false);
            return IdentityResult.Success;
        }

        private async Task DeleteAccountAsync(Account account, string role)
{
    var persistedAccount = await _userManager.FindByIdAsync(account.Id);
    if (persistedAccount == null)
        return;

    var deleteResult = await _userManager.DeleteAsync(persistedAccount);

    if (!deleteResult.Succeeded)
    {
        _logger.LogError(
            "Failed to clean up an account after {Role} registration failed: {Errors}",
            role,
            string.Join("; ", deleteResult.Errors.Select(e => e.Description)));
    }
}
    }
}
