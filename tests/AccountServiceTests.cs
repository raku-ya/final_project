using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FinalProject.Tests;

public class AccountServiceTests
{
    private sealed class TestFixture : IAsyncDisposable
    {
        public ServiceProvider Provider { get; }
        public IServiceScope Scope { get; }
        public ApplicationDbContext Context { get; }
        public UserManager<Account> UserManager { get; }
        public SignInManager<Account> SignInManager { get; }
        public RoleManager<IdentityRole> RoleManager { get; }
        public AccountService Service { get; }

        public TestFixture()
        {
            var services = new ServiceCollection();
            var dbName = $"AccountServiceTests_{Guid.NewGuid()}";

            services.AddLogging();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(dbName)
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));

            services.AddIdentity<Account, IdentityRole>(options =>
                {
                    options.Password.RequireDigit = true;
                    options.Password.RequireLowercase = true;
                    options.Password.RequireUppercase = true;
                    options.Password.RequireNonAlphanumeric = false;
                    options.Password.RequiredLength = 6;
                    options.Lockout.MaxFailedAccessAttempts = 3;
                    options.Lockout.AllowedForNewUsers = true;
                })
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddDefaultTokenProviders();

            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();

            Provider = services.BuildServiceProvider();
            Scope = Provider.CreateScope();

            var httpContext = new DefaultHttpContext { RequestServices = Scope.ServiceProvider };
            Scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = httpContext;

            Context = Scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            UserManager = Scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
            SignInManager = Scope.ServiceProvider.GetRequiredService<SignInManager<Account>>();
            RoleManager = Scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            Service = new AccountService(
                UserManager,
                SignInManager,
                Context,
                NullLogger<AccountService>.Instance);
        }

        public async Task SeedRolesAsync(params string[] roles)
        {
            foreach (var role in roles)
            {
                if (!await RoleManager.RoleExistsAsync(role))
                {
                    await RoleManager.CreateAsync(new IdentityRole(role));
                }
            }
        }

        public ValueTask DisposeAsync()
        {
            Scope.Dispose();
            return Provider.DisposeAsync();
        }
    }

    private sealed class StubUserManager : UserManager<Account>
    {
        private readonly Func<Account, string, Task<IdentityResult>>? _onAddToRole;
        private readonly Func<Account, Task<IdentityResult>>? _onDelete;

        public bool DeleteCalled { get; private set; }

        public StubUserManager(
            IUserStore<Account> store,
            IOptions<IdentityOptions> optionsAccessor,
            IPasswordHasher<Account> passwordHasher,
            IEnumerable<IUserValidator<Account>> userValidators,
            IEnumerable<IPasswordValidator<Account>> passwordValidators,
            ILookupNormalizer keyNormalizer,
            IdentityErrorDescriber errors,
            IServiceProvider services,
            ILogger<UserManager<Account>> logger,
            Func<Account, string, Task<IdentityResult>>? onAddToRole = null,
            Func<Account, Task<IdentityResult>>? onDelete = null)
            : base(store, optionsAccessor, passwordHasher, userValidators, passwordValidators,
                keyNormalizer, errors, services, logger)
        {
            _onAddToRole = onAddToRole;
            _onDelete = onDelete;
        }

        public override Task<IdentityResult> AddToRoleAsync(Account user, string role)
            => _onAddToRole != null ? _onAddToRole(user, role) : base.AddToRoleAsync(user, role);

        public override Task<IdentityResult> DeleteAsync(Account user)
        {
            DeleteCalled = true;
            return _onDelete != null ? _onDelete(user) : base.DeleteAsync(user);
        }
    }

    private sealed class ThrowingDbContext : ApplicationDbContext
    {
        public ThrowingDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            var addingProfile = ChangeTracker.Entries()
                .Any(e => e.State == EntityState.Added && (e.Entity is Customer || e.Entity is Store));

            if (addingProfile)
                throw new DbUpdateException("Simulated DB failure.");

            return base.SaveChangesAsync(cancellationToken);
        }
    }

    private static StubUserManager CreateStubUserManager(
        TestFixture fx,
        Func<Account, string, Task<IdentityResult>>? onAddToRole = null,
        Func<Account, Task<IdentityResult>>? onDelete = null)
    {
        var sp = fx.Scope.ServiceProvider;
        return new StubUserManager(
            sp.GetRequiredService<IUserStore<Account>>(),
            sp.GetRequiredService<IOptions<IdentityOptions>>(),
            sp.GetRequiredService<IPasswordHasher<Account>>(),
            sp.GetServices<IUserValidator<Account>>(),
            sp.GetServices<IPasswordValidator<Account>>(),
            sp.GetRequiredService<ILookupNormalizer>(),
            sp.GetRequiredService<IdentityErrorDescriber>(),
            sp,
            NullLogger<UserManager<Account>>.Instance,
            onAddToRole,
            onDelete);
    }

    [Fact]
    public async Task RegisterCustomerAsync_CreatesAccountRoleAndTrimmedCustomerProfile()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Customer);

        var result = await fx.Service.RegisterCustomerAsync(
            "  customer@example.com  ",
            "Pass123",
            "  Juan Dela Cruz  ");

        Assert.True(result.Succeeded);

        var account = await fx.UserManager.FindByEmailAsync("customer@example.com");
        Assert.NotNull(account);
        Assert.Equal("customer@example.com", account!.UserName);
        Assert.True(await fx.UserManager.IsInRoleAsync(account, AppRoles.Customer));

        var customer = await fx.Context.Customers.SingleAsync();
        Assert.Equal(account.Id, customer.AccountId);
        Assert.Equal("Juan Dela Cruz", customer.DisplayName);
    }

    [Fact]
    public async Task RegisterCustomerAsync_FailsWhenEmailAlreadyExists()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Customer);

        var first = await fx.Service.RegisterCustomerAsync("dup@example.com", "Pass123", "First");
        Assert.True(first.Succeeded);

        var second = await fx.Service.RegisterCustomerAsync("dup@example.com", "Pass123", "Second");
        Assert.False(second.Succeeded);
        Assert.Single(await fx.Context.Customers.ToListAsync());
    }

    [Fact]
    public async Task RegisterCustomerAsync_DeletesAccountWhenRoleMissing()
    {
        await using var fx = new TestFixture();
        // Intentionally do NOT seed AppRoles.Customer so AddToRoleAsync throws/fails.

        var act = () => fx.Service.RegisterCustomerAsync("norole@example.com", "Pass123", "No Role");

        // Identity throws InvalidOperationException when a role does not exist.
        await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.Empty(await fx.Context.Customers.ToListAsync());
    }

    [Fact]
    public async Task RegisterCustomerAsync_WhenAddToRoleFails_RollsBackAndDeletesAccount()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Customer);

        var stubUserManager = CreateStubUserManager(
            fx,
            onAddToRole: (_, _) => Task.FromResult(
                IdentityResult.Failed(new IdentityError { Description = "Role failed." })));

        var service = new AccountService(
            stubUserManager,
            fx.SignInManager,
            fx.Context,
            NullLogger<AccountService>.Instance);

        var result = await service.RegisterCustomerAsync("failrole@example.com", "Pass123", "Test User");

        Assert.False(result.Succeeded);
        Assert.Equal("Role failed.", Assert.Single(result.Errors).Description);
        Assert.True(stubUserManager.DeleteCalled);
        Assert.Empty(await fx.Context.Customers.ToListAsync());
        Assert.Null(await fx.UserManager.FindByEmailAsync("failrole@example.com"));
    }

    [Fact]
    public async Task RegisterCustomerAsync_WhenAddToRoleAndDeleteFail_StillReturnsRoleError()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Customer);

        var stubUserManager = CreateStubUserManager(
            fx,
            onAddToRole: (_, _) => Task.FromResult(
                IdentityResult.Failed(new IdentityError { Description = "Role failed." })),
            onDelete: _ => Task.FromResult(
                IdentityResult.Failed(new IdentityError { Description = "Delete failed." })));

        var service = new AccountService(
            stubUserManager,
            fx.SignInManager,
            fx.Context,
            NullLogger<AccountService>.Instance);

        var result = await service.RegisterCustomerAsync("cleanupfail@example.com", "Pass123", "Test User");

        Assert.False(result.Succeeded);
        Assert.Equal("Role failed.", Assert.Single(result.Errors).Description);
        Assert.True(stubUserManager.DeleteCalled);
        Assert.Empty(await fx.Context.Customers.ToListAsync());
    }

    [Fact]
    public async Task RegisterCustomerAsync_WhenSaveChangesThrowsDbUpdateException_RollsBackAndDeletesAccount()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Customer);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"AccountServiceDbFail_{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        await using var throwingContext = new ThrowingDbContext(options);

        var stubUserManager = CreateStubUserManager(fx);
        var service = new AccountService(
            stubUserManager,
            fx.SignInManager,
            throwingContext,
            NullLogger<AccountService>.Instance);

        var result = await service.RegisterCustomerAsync("dbfail@example.com", "Pass123", "Test User");

        Assert.False(result.Succeeded);
        Assert.Equal("Registration could not be completed. Please try again.", Assert.Single(result.Errors).Description);
        Assert.True(stubUserManager.DeleteCalled);
        Assert.Empty(await throwingContext.Customers.ToListAsync());
        Assert.Null(await fx.UserManager.FindByEmailAsync("dbfail@example.com"));
    }

    [Fact]
    public async Task RegisterStoreAsync_CreatesPendingStoreWithSevenClosedHours()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Store);

        var result = await fx.Service.RegisterStoreAsync(
            "  stall@example.com  ",
            "Pass123",
            "  Lagoon Silog  ",
            "  Best silog  ",
            stallNumber: 5);

        Assert.True(result.Succeeded);

        var account = await fx.UserManager.FindByEmailAsync("stall@example.com");
        Assert.NotNull(account);
        Assert.True(await fx.UserManager.IsInRoleAsync(account!, AppRoles.Store));

        var store = await fx.Context.Stores.SingleAsync();
        Assert.Equal(account.Id, store.AccountId);
        Assert.Equal("Lagoon Silog", store.Name);
        Assert.Equal("Best silog", store.Description);
        Assert.Equal(5, store.StallNumber);
        Assert.Equal(StoreApprovalStatus.Pending, store.ApprovalStatus);

        var hours = await fx.Context.StoreHours.Where(h => h.StoreId == account.Id).ToListAsync();
        Assert.Equal(7, hours.Count);
        Assert.All(hours, h => Assert.True(h.IsClosed));
    }

    [Fact]
    public async Task LoginAsync_ReturnsInvalidCredentials_WhenUserMissingOrWrongPassword()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Customer);
        await fx.Service.RegisterCustomerAsync("user@example.com", "Pass123", "User");

        var missing = await fx.Service.LoginAsync("missing@example.com", "Pass123", false);
        Assert.Equal(AccountLoginStatus.InvalidCredentials, missing.Status);

        var wrongPass = await fx.Service.LoginAsync("  user@example.com  ", "Wrong123", false);
        Assert.Equal(AccountLoginStatus.InvalidCredentials, wrongPass.Status);
    }

    [Fact]
    public async Task LoginAsync_ReturnsAdminKind_WhenAdminLogsIn()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Admin);

        var admin = new Account { UserName = "admin@example.com", Email = "admin@example.com", CreatedAt = DateTime.UtcNow };
        Assert.True((await fx.UserManager.CreateAsync(admin, "Pass123")).Succeeded);
        Assert.True((await fx.UserManager.AddToRoleAsync(admin, AppRoles.Admin)).Succeeded);

        var result = await fx.Service.LoginAsync("admin@example.com", "Pass123", false);
        Assert.Equal(AccountLoginStatus.Succeeded, result.Status);
        Assert.Equal(AccountKind.Admin, result.AccountKind);
    }

    [Fact]
    public async Task LoginAsync_ReturnsStoreKindAndApprovalStatus_WhenStoreHasProfile()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Store);
        await fx.Service.RegisterStoreAsync("store@example.com", "Pass123", "My Stall", null, 2);

        var result = await fx.Service.LoginAsync("store@example.com", "Pass123", false);
        Assert.Equal(AccountLoginStatus.Succeeded, result.Status);
        Assert.Equal(AccountKind.Store, result.AccountKind);
        Assert.Equal(StoreApprovalStatus.Pending, result.StoreApprovalStatus);
    }

    [Fact]
    public async Task LoginAsync_ReturnsStoreProfileMissing_WhenStoreAccountHasNoStoreRow()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Store);

        var account = new Account { UserName = "orphan@example.com", Email = "orphan@example.com", CreatedAt = DateTime.UtcNow };
        Assert.True((await fx.UserManager.CreateAsync(account, "Pass123")).Succeeded);
        Assert.True((await fx.UserManager.AddToRoleAsync(account, AppRoles.Store)).Succeeded);

        var result = await fx.Service.LoginAsync("orphan@example.com", "Pass123", false);
        Assert.Equal(AccountLoginStatus.StoreProfileMissing, result.Status);
    }

    [Fact]
    public async Task LoginAsync_ReturnsCustomerKind_WhenCustomerLogsIn()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Customer);
        await fx.Service.RegisterCustomerAsync("cust@example.com", "Pass123", "Cust");

        var result = await fx.Service.LoginAsync("cust@example.com", "Pass123", false);
        Assert.Equal(AccountLoginStatus.Succeeded, result.Status);
        Assert.Equal(AccountKind.Customer, result.AccountKind);
    }

    [Fact]
    public async Task LoginAsync_ReturnsRoleMissing_WhenAccountHasNoRole()
    {
        await using var fx = new TestFixture();
        var account = new Account { UserName = "norole@example.com", Email = "norole@example.com", CreatedAt = DateTime.UtcNow };
        Assert.True((await fx.UserManager.CreateAsync(account, "Pass123")).Succeeded);

        var result = await fx.Service.LoginAsync("norole@example.com", "Pass123", false);
        Assert.Equal(AccountLoginStatus.RoleMissing, result.Status);
    }

    [Fact]
    public async Task LogoutAsync_CompletesWithoutError()
    {
        await using var fx = new TestFixture();
        await fx.Service.LogoutAsync();
    }

    [Fact]
    public async Task ResetPasswordAsync_WhenAccountNotFound_ReturnsInvalidTokenError()
    {
        await using var fx = new TestFixture();

        var result = await fx.Service.ResetPasswordAsync("missing@example.com", "token", "NewPass123");

        Assert.False(result.Succeeded);
        Assert.Equal("InvalidToken", Assert.Single(result.Errors).Code);
    }

    [Fact]
    public async Task ResetPasswordAsync_ChangesPassword_WhenTokenIsValid()
    {
        await using var fx = new TestFixture();
        await fx.SeedRolesAsync(AppRoles.Customer);
        Assert.True((await fx.Service.RegisterCustomerAsync("reset@example.com", "OldPass123", "Reset User")).Succeeded);

        var account = await fx.UserManager.FindByEmailAsync("reset@example.com");
        var token = await fx.UserManager.GeneratePasswordResetTokenAsync(account!);

        var result = await fx.Service.ResetPasswordAsync("  reset@example.com  ", token, "NewPass123");

        Assert.True(result.Succeeded);
        Assert.True(await fx.UserManager.CheckPasswordAsync(account!, "NewPass123"));
    }
}