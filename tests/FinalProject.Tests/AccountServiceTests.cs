using FinalProject.Data;
using FinalProject.Models;
using FinalProject.Models.Enums;
using FinalProject.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinalProject.Tests;

[TestFixture]
public class AccountServiceTests
{
    private sealed class AccountHarness : IAsyncDisposable
    {
        public SqliteConnection Connection { get; }
        public ServiceProvider Provider { get; }
        public IServiceScope Scope { get; }
        public ApplicationDbContext Context { get; }
        public UserManager<Account> UserManager { get; }
        public SignInManager<Account> SignInManager { get; }
        public RoleManager<IdentityRole> RoleManager { get; }
        public AccountService Service { get; }

        private AccountHarness(
            SqliteConnection connection,
            ServiceProvider provider,
            IServiceScope scope)
        {
            Connection = connection;
            Provider = provider;
            Scope = scope;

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

        private sealed class TestHttpContextAccessor : IHttpContextAccessor
        {
            public HttpContext? HttpContext { get; set; }
        }

        public static async Task<AccountHarness> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(connection));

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

            services.AddSingleton<IHttpContextAccessor, TestHttpContextAccessor>();

            var provider = services.BuildServiceProvider();
            var scope = provider.CreateScope();

            var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = httpContext;

            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await context.Database.EnsureCreatedAsync();

            return new AccountHarness(connection, provider, scope);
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

        public async ValueTask DisposeAsync()
        {
            Scope.Dispose();
            await Provider.DisposeAsync();
            await Connection.DisposeAsync();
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
            var profileEntries = ChangeTracker.Entries()
                .Where(e => e.State == EntityState.Added && (e.Entity is Customer || e.Entity is Store))
                .ToList();

            if (profileEntries.Count > 0)
            {
                foreach (var entry in profileEntries)
                {
                    entry.State = EntityState.Detached;
                }

                throw new DbUpdateException("Simulated DB failure.");
            }

            return base.SaveChangesAsync(cancellationToken);
        }
    }

    private static StubUserManager CreateStubUserManager(
        AccountHarness fx,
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

    [Test]
    public async Task RegisterCustomerAsync_CreatesAccountRoleAndTrimmedCustomerProfile()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Customer);

        var result = await fx.Service.RegisterCustomerAsync(
            "  customer@example.com  ",
            "Pass123",
            "  Juan Dela Cruz  ");

        Assert.That(result.Succeeded, Is.True);

        var account = await fx.UserManager.FindByEmailAsync("customer@example.com");
        Assert.That(account, Is.Not.Null);
        Assert.That(account!.UserName, Is.EqualTo("customer@example.com"));
        Assert.That(await fx.UserManager.IsInRoleAsync(account, AppRoles.Customer), Is.True);

        var customer = await fx.Context.Customers.SingleAsync();
        Assert.That(customer.AccountId, Is.EqualTo(account.Id));
        Assert.That(customer.DisplayName, Is.EqualTo("Juan Dela Cruz"));
    }

    [Test]
    public async Task RegisterCustomerAsync_FailsWhenEmailAlreadyExists()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Customer);

        var first = await fx.Service.RegisterCustomerAsync("dup@example.com", "Pass123", "First");
        Assert.That(first.Succeeded, Is.True);

        var second = await fx.Service.RegisterCustomerAsync("dup@example.com", "Pass123", "Second");
        Assert.That(second.Succeeded, Is.False);
        Assert.That(await fx.Context.Customers.ToListAsync(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task RegisterCustomerAsync_DeletesAccountWhenRoleMissing()
    {
        await using var fx = await AccountHarness.CreateAsync();
        // Intentionally do NOT seed AppRoles.Customer so AddToRoleAsync throws/fails.

        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await fx.Service.RegisterCustomerAsync("norole@example.com", "Pass123", "No Role"));

        Assert.That(await fx.Context.Customers.ToListAsync(), Is.Empty);
    }

    [Test]
    public async Task RegisterCustomerAsync_WhenAddToRoleFails_RollsBackAndDeletesAccount()
    {
        await using var fx = await AccountHarness.CreateAsync();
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

        Assert.That(result.Succeeded, Is.False);
        var errors = result.Errors.ToList();
        Assert.That(errors, Has.Count.EqualTo(1));
        Assert.That(errors[0].Description, Is.EqualTo("Role failed."));
        Assert.That(stubUserManager.DeleteCalled, Is.True);
        Assert.That(await fx.Context.Customers.ToListAsync(), Is.Empty);
        Assert.That(await fx.UserManager.FindByEmailAsync("failrole@example.com"), Is.Null);
    }

    [Test]
    public async Task RegisterCustomerAsync_WhenAddToRoleAndDeleteFail_StillReturnsRoleError()
    {
        await using var fx = await AccountHarness.CreateAsync();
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

        Assert.That(result.Succeeded, Is.False);
        var errors = result.Errors.ToList();
        Assert.That(errors, Has.Count.EqualTo(1));
        Assert.That(errors[0].Description, Is.EqualTo("Role failed."));
        Assert.That(stubUserManager.DeleteCalled, Is.True);
        Assert.That(await fx.Context.Customers.ToListAsync(), Is.Empty);
    }

    [Test]
    public async Task RegisterCustomerAsync_WhenSaveChangesThrowsDbUpdateException_RollsBackAndDeletesAccount()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Customer);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(fx.Connection)
            .Options;

        await using var throwingContext = new ThrowingDbContext(options);

        var sp = fx.Scope.ServiceProvider;
        var throwingStore = new UserStore<Account, IdentityRole, ApplicationDbContext>(throwingContext);
        var stubUserManager = new StubUserManager(
            throwingStore,
            sp.GetRequiredService<IOptions<IdentityOptions>>(),
            sp.GetRequiredService<IPasswordHasher<Account>>(),
            sp.GetServices<IUserValidator<Account>>(),
            sp.GetServices<IPasswordValidator<Account>>(),
            sp.GetRequiredService<ILookupNormalizer>(),
            sp.GetRequiredService<IdentityErrorDescriber>(),
            sp,
            NullLogger<UserManager<Account>>.Instance);

        var service = new AccountService(
            stubUserManager,
            fx.SignInManager,
            throwingContext,
            NullLogger<AccountService>.Instance);

        var result = await service.RegisterCustomerAsync("dbfail@example.com", "Pass123", "Test User");

        Assert.That(result.Succeeded, Is.False);
        var errors = result.Errors.ToList();
        Assert.That(errors, Has.Count.EqualTo(1));
        Assert.That(errors[0].Description, Is.EqualTo("Registration could not be completed. Please try again."));
        Assert.That(stubUserManager.DeleteCalled, Is.True);
        Assert.That(await throwingContext.Customers.ToListAsync(), Is.Empty);
        Assert.That(await fx.UserManager.FindByEmailAsync("dbfail@example.com"), Is.Null);
    }

    [Test]
    public async Task RegisterStoreAsync_CreatesPendingStoreWithSevenClosedHours()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Store);

        var result = await fx.Service.RegisterStoreAsync(
            "  stall@example.com  ",
            "Pass123",
            "  Lagoon Silog  ",
            "  Best silog  ",
            stallNumber: 5);

        Assert.That(result.Succeeded, Is.True);

        var account = await fx.UserManager.FindByEmailAsync("stall@example.com");
        Assert.That(account, Is.Not.Null);
        Assert.That(await fx.UserManager.IsInRoleAsync(account!, AppRoles.Store), Is.True);

        var store = await fx.Context.Stores.SingleAsync();
        Assert.That(store.AccountId, Is.EqualTo(account!.Id));
        Assert.That(store.Name, Is.EqualTo("Lagoon Silog"));
        Assert.That(store.Description, Is.EqualTo("Best silog"));
        Assert.That(store.StallNumber, Is.EqualTo(5));
        Assert.That(store.ApprovalStatus, Is.EqualTo(StoreApprovalStatus.Pending));

        var hours = await fx.Context.StoreHours.Where(h => h.StoreId == account.Id).ToListAsync();
        Assert.That(hours, Has.Count.EqualTo(7));
        Assert.That(hours.All(h => h.IsClosed), Is.True);
    }

    [Test]
    public async Task LoginAsync_ReturnsInvalidCredentials_WhenUserMissingOrWrongPassword()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Customer);
        await fx.Service.RegisterCustomerAsync("user@example.com", "Pass123", "User");

        var missing = await fx.Service.LoginAsync("missing@example.com", "Pass123", false);
        Assert.That(missing.Status, Is.EqualTo(AccountLoginStatus.InvalidCredentials));

        var wrongPass = await fx.Service.LoginAsync("  user@example.com  ", "Wrong123", false);
        Assert.That(wrongPass.Status, Is.EqualTo(AccountLoginStatus.InvalidCredentials));
    }

    [Test]
    public async Task LoginAsync_ReturnsAdminKind_WhenAdminLogsIn()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Admin);

        var admin = new Account { UserName = "admin@example.com", Email = "admin@example.com", CreatedAt = DateTime.UtcNow };
        Assert.That((await fx.UserManager.CreateAsync(admin, "Pass123")).Succeeded, Is.True);
        Assert.That((await fx.UserManager.AddToRoleAsync(admin, AppRoles.Admin)).Succeeded, Is.True);

        var result = await fx.Service.LoginAsync("admin@example.com", "Pass123", false);
        Assert.That(result.Status, Is.EqualTo(AccountLoginStatus.Succeeded));
        Assert.That(result.AccountKind, Is.EqualTo(AccountKind.Admin));
    }

    [Test]
    public async Task LoginAsync_ReturnsStoreKindAndApprovalStatus_WhenStoreHasProfile()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Store);
        await fx.Service.RegisterStoreAsync("store@example.com", "Pass123", "My Stall", null, 2);

        var result = await fx.Service.LoginAsync("store@example.com", "Pass123", false);
        Assert.That(result.Status, Is.EqualTo(AccountLoginStatus.Succeeded));
        Assert.That(result.AccountKind, Is.EqualTo(AccountKind.Store));
        Assert.That(result.StoreApprovalStatus, Is.EqualTo(StoreApprovalStatus.Pending));
    }

    [Test]
    public async Task LoginAsync_ReturnsStoreProfileMissing_WhenStoreAccountHasNoStoreRow()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Store);

        var account = new Account { UserName = "orphan@example.com", Email = "orphan@example.com", CreatedAt = DateTime.UtcNow };
        Assert.That((await fx.UserManager.CreateAsync(account, "Pass123")).Succeeded, Is.True);
        Assert.That((await fx.UserManager.AddToRoleAsync(account, AppRoles.Store)).Succeeded, Is.True);

        var result = await fx.Service.LoginAsync("orphan@example.com", "Pass123", false);
        Assert.That(result.Status, Is.EqualTo(AccountLoginStatus.StoreProfileMissing));
    }

    [Test]
    public async Task LoginAsync_ReturnsCustomerKind_WhenCustomerLogsIn()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Customer);
        await fx.Service.RegisterCustomerAsync("cust@example.com", "Pass123", "Cust");

        var result = await fx.Service.LoginAsync("cust@example.com", "Pass123", false);
        Assert.That(result.Status, Is.EqualTo(AccountLoginStatus.Succeeded));
        Assert.That(result.AccountKind, Is.EqualTo(AccountKind.Customer));
    }

    [Test]
    public async Task LoginAsync_ReturnsRoleMissing_WhenAccountHasNoRole()
    {
        await using var fx = await AccountHarness.CreateAsync();
        var account = new Account { UserName = "norole@example.com", Email = "norole@example.com", CreatedAt = DateTime.UtcNow };
        Assert.That((await fx.UserManager.CreateAsync(account, "Pass123")).Succeeded, Is.True);

        var result = await fx.Service.LoginAsync("norole@example.com", "Pass123", false);
        Assert.That(result.Status, Is.EqualTo(AccountLoginStatus.RoleMissing));
    }

    [Test]
    public async Task LogoutAsync_CompletesWithoutError()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.Service.LogoutAsync();
    }

    [Test]
    public async Task ResetPasswordAsync_WhenAccountNotFound_ReturnsInvalidTokenError()
    {
        await using var fx = await AccountHarness.CreateAsync();

        var result = await fx.Service.ResetPasswordAsync("missing@example.com", "token", "NewPass123");

        Assert.That(result.Succeeded, Is.False);
        var errors = result.Errors.ToList();
        Assert.That(errors, Has.Count.EqualTo(1));
        Assert.That(errors[0].Code, Is.EqualTo("InvalidToken"));
    }

    [Test]
    public async Task ResetPasswordAsync_ChangesPassword_WhenTokenIsValid()
    {
        await using var fx = await AccountHarness.CreateAsync();
        await fx.SeedRolesAsync(AppRoles.Customer);
        Assert.That((await fx.Service.RegisterCustomerAsync("reset@example.com", "OldPass123", "Reset User")).Succeeded, Is.True);

        var account = await fx.UserManager.FindByEmailAsync("reset@example.com");
        var token = await fx.UserManager.GeneratePasswordResetTokenAsync(account!);

        var result = await fx.Service.ResetPasswordAsync("  reset@example.com  ", token, "NewPass123");

        Assert.That(result.Succeeded, Is.True);
        Assert.That(await fx.UserManager.CheckPasswordAsync(account!, "NewPass123"), Is.True);
    }
}