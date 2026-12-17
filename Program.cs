using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using FinalProject.Data;
using FinalProject.Models;
using Microsoft.AspNetCore.Identity;
using DotNetEnv;
using FinalProject.Models.Enums;
using FinalProject.Services;
using Azure.Communication.Email;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity.UI.Services;

Env.Load(Path.Combine(
    Directory.GetCurrentDirectory(),
    ".env"
));

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();

builder.Services.AddControllersWithViews();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IHomeService, HomeService>();
builder.Services.AddScoped<IStoreService, StoreService>();
builder.Services.AddScoped<IImageUploadService, ImageUploadService>();
builder.Services.AddSingleton<IImageSanitizer, SkiaImageSanitizer>();
builder.Services.AddSingleton<IFileStorage, AzureBlobFileStorage>();
builder.Services.AddHostedService<FileCleanupWorker>();

builder.Services
    .AddOptions<AzureFileStorageOptions>()
    .Bind(builder.Configuration.GetSection("AzureStorage"))
    .Validate(options =>
            !string.IsNullOrWhiteSpace(options.ConnectionString) ^
            !string.IsNullOrWhiteSpace(options.ServiceUri),
        "Configure exactly one of AzureStorage:ConnectionString or AzureStorage:ServiceUri.")
    .Validate(options =>
            Regex.IsMatch(
                options.ContainerName,
                "^[a-z0-9](?:[a-z0-9-]{1,61}[a-z0-9])$"),
        "AzureStorage:ContainerName must be a valid Azure Blob container name.")
    .Validate(options =>
            options.ReadSasDurationMinutes is >= 1 and <= 60,
        "AzureStorage:ReadSasDurationMinutes must be between 1 and 60.")
    .ValidateOnStart();

builder.Services.AddSingleton(serviceProvider =>
{
    var options = serviceProvider
        .GetRequiredService<Microsoft.Extensions.Options.IOptions<AzureFileStorageOptions>>()
        .Value;

    if (!string.IsNullOrWhiteSpace(options.ConnectionString))
        return new BlobServiceClient(options.ConnectionString);

    if (!Uri.TryCreate(options.ServiceUri, UriKind.Absolute, out var serviceUri) ||
        serviceUri.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException(
            "AzureStorage:ServiceUri must be an absolute HTTPS URI.");
    }

    return new BlobServiceClient(
        serviceUri,
        new ManagedIdentityCredential(new ManagedIdentityCredentialOptions()));
});

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
    )
);

builder.Services.AddOptions<AcsEmailOptions>()
    .Bind(builder.Configuration.GetSection(AcsEmailOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton(sp => 
    new EmailClient(sp.GetRequiredService<IOptions<AcsEmailOptions>>().Value.ConnectionString));

builder.Services.AddTransient<IEmailSender, AzureEmailSender>();

builder.Services
    .Configure<DataProtectionTokenProviderOptions>(options =>
        options.TokenLifespan = TimeSpan.FromHours(1));

builder.Services
    .AddIdentity<Account, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Password.RequireUppercase = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";

    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;

    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.SlidingExpiration = true;
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("CustomerOnly", policy =>
        policy.RequireRole(AppRoles.Customer));

    options.AddPolicy("StoreOnly", policy =>
        policy.RequireRole(AppRoles.Store));

    options.AddPolicy("AdminOnly", policy =>
        policy.RequireRole(AppRoles.Admin));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("image-uploads", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromHours(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var fileStorage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
    await fileStorage.ValidateContainerIsPrivateAsync();

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    
    string[] roles = { AppRoles.Customer, AppRoles.Store, AppRoles.Admin };

    foreach (string role in roles)
    {
        if (!await roleManager.RoleExistsAsync(role))
        {
            await roleManager.CreateAsync(new IdentityRole(role));
        }
    }

    var userManager = scope.ServiceProvider
        .GetRequiredService<UserManager<Account>>();

    var adminEmail = builder.Configuration["AdminSeed:Email"];
    var adminPassword = builder.Configuration["AdminSeed:Password"];

    if (!string.IsNullOrWhiteSpace(adminEmail) &&
        !string.IsNullOrWhiteSpace(adminPassword))
    {
        var admin = await userManager.FindByEmailAsync(adminEmail);

        if (admin == null)
        {
            admin = new Account
            {
                UserName = adminEmail,
                Email = adminEmail,
                CreatedAt = DateTime.UtcNow
            };

            var result = await userManager.CreateAsync(admin, adminPassword);

            if (!result.Succeeded)
            {
                throw new Exception(
                    "Admin creation failed: " +
                    string.Join("; ", result.Errors.Select(e => e.Description)));
            }
        }

        if (!await userManager.IsInRoleAsync(admin, AppRoles.Admin))
        {
            var result = await userManager.AddToRoleAsync(admin, AppRoles.Admin);

            if (!result.Succeeded)
            {
                throw new Exception("Failed to assign Admin role.");
            }
        }
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.Use(async (context, next) =>
{
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    await next();
});

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();

app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
