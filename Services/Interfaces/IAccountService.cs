using Microsoft.AspNetCore.Identity;

namespace FinalProject.Services
{
    public interface IAccountService
    {
        Task<IdentityResult> RegisterCustomerAsync(
            string email,
            string password,
            string displayName);

        Task<IdentityResult> RegisterStoreAsync(
            string email,
            string password,
            string storeName,
            string? description,
            int? stallNumber);

        Task<AccountLoginResult> LoginAsync(
            string email,
            string password,
            bool rememberMe);

        Task<bool> RequestPasswordResetAsync(
            string email,
            Func<string, string> createResetLink);

        Task<IdentityResult> ResetPasswordAsync(
            string email,
            string token,
            string newPassword);

        Task LogoutAsync();
    }
}
