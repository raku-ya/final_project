using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Services;
using Xunit;

namespace FinalProject.Tests
{
    public class PasswordResetTests
    {
        [Fact]
        public async Task RequestPasswordResetAsync_UsesSameAvailabilityResultForKnownAndUnknownEmails()
        {
            using var provider = CreateIdentityProvider();
            using var scope = provider.CreateScope();
            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<Account>>();
            var signInManager = scope.ServiceProvider
                .GetRequiredService<SignInManager<Account>>();
            var context = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
            var emailSender = new RecordingEmailSender();
            var service = new AccountService(
                userManager,
                signInManager,
                context,
                NullLogger<AccountService>.Instance,
                emailSender);

            var account = new Account
            {
                UserName = "known@example.com",
                Email = "known@example.com"
            };
            var createResult = await userManager.CreateAsync(
                account,
                "CurrentPassword1!");
            Assert.True(createResult.Succeeded);

            var unknownEmailResult = await service.RequestPasswordResetAsync(
                "unknown@example.com",
                _ => "https://example.com/reset");
            var knownEmailResult = await service.RequestPasswordResetAsync(
                account.Email,
                token => $"https://example.com/reset?token={token}");

            Assert.True(unknownEmailResult);
            Assert.Equal(unknownEmailResult, knownEmailResult);
            Assert.Single(emailSender.Messages);
        }

        [Fact]
        public async Task RequestPasswordResetAsync_WithoutSenderDoesNotCreateResetLink()
        {
            using var provider = CreateIdentityProvider();
            using var scope = provider.CreateScope();
            var service = scope.ServiceProvider
                .GetRequiredService<IAccountService>();
            var linkCreated = false;

            var deliveryAvailable = await service.RequestPasswordResetAsync(
                "person@example.com",
                _ =>
                {
                    linkCreated = true;
                    return "https://example.com/reset";
                });

            Assert.False(deliveryAvailable);
            Assert.False(linkCreated);
        }

        [Fact]
        public async Task ResetPasswordAsync_SucceedsOnceAndInvalidatesToken()
        {
            using var provider = CreateIdentityProvider();
            using var scope = provider.CreateScope();
            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<Account>>();
            var signInManager = scope.ServiceProvider
                .GetRequiredService<SignInManager<Account>>();
            var context = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
            var emailSender = new RecordingEmailSender();
            var service = new AccountService(
                userManager,
                signInManager,
                context,
                NullLogger<AccountService>.Instance,
                emailSender);

            var account = new Account
            {
                UserName = "known@example.com",
                Email = "known@example.com"
            };
            var createResult = await userManager.CreateAsync(
                account,
                "CurrentPassword1!");
            Assert.True(createResult.Succeeded);

            await service.RequestPasswordResetAsync(
                account.Email,
                token => $"https://example.com/reset?token={token}");

            var htmlMessage = emailSender.Messages.Single().Body;
            var linkStart = htmlMessage.IndexOf("href=\"", StringComparison.Ordinal) + 6;
            var linkEnd = htmlMessage.IndexOf('"', linkStart);
            var resetLink = System.Net.WebUtility.HtmlDecode(
                htmlMessage[linkStart..linkEnd]);
            var encodedToken = QueryHelpers.ParseQuery(new Uri(resetLink).Query)["token"];
            var token = Encoding.UTF8.GetString(
                WebEncoders.Base64UrlDecode(encodedToken!));

            var firstReset = await service.ResetPasswordAsync(
                account.Email,
                token,
                "NewPassword1!");
            var repeatedReset = await service.ResetPasswordAsync(
                account.Email,
                token,
                "AnotherPassword1!");

            Assert.True(firstReset.Succeeded);
            Assert.False(repeatedReset.Succeeded);
            Assert.True(await userManager.CheckPasswordAsync(account, "NewPassword1!"));
        }

        private static ServiceProvider CreateIdentityProvider()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
            services.AddIdentity<Account, IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddDefaultTokenProviders();
            services.Configure<DataProtectionTokenProviderOptions>(options =>
                options.TokenLifespan = TimeSpan.FromHours(1));
            services.AddScoped<IAccountService, AccountService>();

            return services.BuildServiceProvider();
        }

        private sealed class RecordingEmailSender :
            Microsoft.AspNetCore.Identity.UI.Services.IEmailSender
        {
            public List<SentEmail> Messages { get; } = [];

            public Task SendEmailAsync(
                string recipient,
                string subject,
                string body)
            {
                Messages.Add(new SentEmail(recipient, subject, body));
                return Task.CompletedTask;
            }
        }

        private sealed record SentEmail(
            string Recipient,
            string Subject,
            string Body);
    }
}
