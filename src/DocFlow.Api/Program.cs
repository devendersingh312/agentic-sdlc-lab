using DocFlow.Api.Auth;
using DocFlow.Api.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var connectionString = configuration.GetConnectionString("DocFlow")
        ?? throw new InvalidOperationException("Configure the DocFlow database connection.");
    options.UseSqlServer(connectionString);
    // SQL write errors can contain submitted values. The request handler logs sanitized diagnostics.
    options.ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.SaveChangesFailed));
});
builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.User.AllowedUserNameCharacters = string.Empty;
        options.Lockout.AllowedForNewUsers = false;
        options.Password.RequiredLength = PasswordPolicy.MinimumLength;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager();
builder.Services.AddSingleton<PasswordPolicy>();
builder.Services.Replace(ServiceDescriptor.Singleton<IPasswordValidator<ApplicationUser>>(
    services => services.GetRequiredService<PasswordPolicy>()));
builder.Services.Configure<PasswordHasherOptions>(options =>
{
    options.CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3;
    options.IterationCount = 220_000;
});
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.AddAuthorization();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = AuthHttp.CookieName;
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context =>
        AuthHttp.SignInRequired(context.Request.Cookies.ContainsKey(AuthHttp.CookieName))
            .ExecuteAsync(context.HttpContext);
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
    .Configure<TimeProvider>((options, clock) => options.TimeProvider = clock);
builder.Services.AddOptions<SecurityStampValidatorOptions>()
    .Configure<TimeProvider>((options, clock) => options.TimeProvider = clock);

builder.Services.AddOptions<AuthSettings>().BindConfiguration("Auth")
    .Validate(options => options.HasValidThrottleKey(), "Configure Auth:ThrottleKey as a base64-encoded 32-byte key.")
    .Validate(options => options.Session.IdleTimeout > TimeSpan.Zero
        && options.Session.IdleTimeout.TotalSeconds <= int.MaxValue
        && options.Session.IdleTimeout.Ticks % TimeSpan.TicksPerSecond == 0
        && options.Session.AbsoluteLifetime > TimeSpan.Zero,
        "Configure positive session limits with the inactivity limit in whole seconds.")
    .ValidateOnStart();

var protection = builder.Services.AddDataProtection().SetApplicationName("DocFlow");
var keyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
if (!string.IsNullOrWhiteSpace(keyRingPath))
{
    protection.PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));
}

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = AuthHttp.AntiforgeryHeader;
    options.SuppressReadingTokenFromFormBody = true;
    options.Cookie.Name = "__Host-DocFlow.Antiforgery";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
});
builder.Services.AddRateLimiter(options =>
{
    options.AddConcurrencyLimiter(AuthHttp.CredentialRateLimit, limiter =>
    {
        limiter.PermitLimit = 4;
        limiter.QueueLimit = 0;
    });
    options.OnRejected = (context, _) => new ValueTask(AuthHttp.RetryLater().ExecuteAsync(context.HttpContext));
});
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    SuppressDiagnosticsCallback = _ => true,
    ExceptionHandler = async context =>
    {
        context.Response.Headers.CacheControl = "no-store";
        app.Logger.LogWarning("Request failed. Trace identifier {TraceIdentifier}", context.TraceIdentifier);
        await AuthHttp.RetryLater().ExecuteAsync(context);
    },
});

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/auth"))
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!context.Request.IsHttps)
        {
            await AuthHttp.Problem(400, "VALIDATION_FAILED", "HTTPS is required").ExecuteAsync(context);
            return;
        }
    }

    await next(context);
});

var clientPath = app.Environment.IsDevelopment()
    ? Path.GetFullPath("../DocFlow.Web/dist", app.Environment.ContentRootPath)
    : Path.Combine(app.Environment.ContentRootPath, "wwwroot");
if (Directory.Exists(clientPath))
{
    var clientFiles = new PhysicalFileProvider(clientPath);
    app.Lifetime.ApplicationStopped.Register(clientFiles.Dispose);
    app.UseStaticFiles(new StaticFileOptions { FileProvider = clientFiles });
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapAntiforgeryEndpoint();
app.MapRegistrationEndpoint();

var indexPath = Path.Combine(clientPath, "index.html");
foreach (var route in new[] { "/register", "/sign-in", "/app" })
{
    app.MapGet(route, () => File.Exists(indexPath)
        ? Results.File(indexPath, "text/html")
        : Results.NotFound()).AllowAnonymous();
}

app.Run();

public partial class Program;
