using System.Net;
using System.Text.Json;
using DocFlow.Api.Auth;
using DocFlow.Api.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace DocFlow.Api.Tests.Integration;

public sealed class AuthFoundationTests(AuthApplicationFactory factory) : IClassFixture<AuthApplicationFactory>
{
    [Fact]
    public async Task Migration_and_identity_store_work_in_a_dedicated_test_database()
    {
        var seeded = await factory.SeedUnconfirmedAccountAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        Assert.StartsWith("DocFlowTest_", database.Database.GetDbConnection().Database);
        Assert.Contains(await database.Database.GetAppliedMigrationsAsync(), name => name.EndsWith("_InitialAuth"));
        Assert.Empty(await database.AuthSessions.ToListAsync());
        Assert.Empty(await database.AuthSignInAttempts.ToListAsync());
        var user = await users.FindByEmailAsync(seeded.Email.ToUpperInvariant());
        Assert.NotNull(user);
        Assert.Equal(seeded.Id, user.Id);
        Assert.False(user.EmailConfirmed);
        Assert.False(user.LockoutEnabled);
        Assert.True(await users.CheckPasswordAsync(user, seeded.Password));
        Assert.DoesNotContain(factory.Diagnostics, message => message.Contains(seeded.Password, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Antiforgery_endpoint_issues_a_secure_pair_and_validation_requires_its_header()
    {
        using var client = factory.CreateAnonymousClient();
        using var response = await client.GetAsync("/api/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("__Host-DocFlow.Antiforgery=", cookie);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = body.RootElement.GetProperty("requestToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.DoesNotContain(factory.Diagnostics, message => message.Contains(token!, StringComparison.Ordinal));

        await using var scope = factory.Services.CreateAsyncScope();
        var antiforgery = scope.ServiceProvider.GetRequiredService<IAntiforgery>();
        var valid = CreatePost(scope.ServiceProvider, cookie);
        valid.Request.Headers[AuthHttp.AntiforgeryHeader] = token;
        Assert.Null(await AuthHttp.ValidateAntiforgeryAsync(valid, antiforgery));

        var missingHeader = CreatePost(scope.ServiceProvider, cookie);
        var result = await AuthHttp.ValidateAntiforgeryAsync(missingHeader, antiforgery);
        Assert.Equal(403, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }

    [Fact]
    public async Task Http_auth_requests_are_refused_without_redirect_or_cookie()
    {
        using var client = factory.CreateAnonymousClient();
        using var response = await client.GetAsync("http://localhost/api/auth/antiforgery");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Api_paths_never_fall_back_to_the_public_shell()
    {
        using var client = factory.CreateAnonymousClient();
        using var response = await client.GetAsync("/api/auth/unknown");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public void Cookie_and_stamp_settings_use_the_fixture_clock()
    {
        var cookie = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var stamps = factory.Services.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value;
        Assert.Same(factory.Clock, cookie.TimeProvider);
        Assert.Same(factory.Clock, stamps.TimeProvider);
        Assert.Equal(AuthHttp.CookieName, cookie.Cookie.Name);
        Assert.Equal("/", cookie.Cookie.Path);
        Assert.Null(cookie.Cookie.Domain);
        Assert.True(cookie.Cookie.HttpOnly);
        Assert.Equal(CookieSecurePolicy.Always, cookie.Cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Lax, cookie.Cookie.SameSite);
        Assert.False(cookie.SlidingExpiration);
    }

    private static DefaultHttpContext CreatePost(IServiceProvider services, string cookie)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = HttpMethods.Post;
        context.Request.Scheme = "https";
        context.Request.Headers.Cookie = cookie.Split(';', 2)[0];
        return context;
    }
}
