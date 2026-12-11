using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DocFlow.Api.Auth;
using DocFlow.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DocFlow.Api.Tests.Integration;

public sealed class RegistrationTests(AuthApplicationFactory factory) : IClassFixture<AuthApplicationFactory>
{
    private const string Path = "/api/auth/register";

    [Theory]
    [InlineData("{", "application/json", 400, "VALIDATION_FAILED")]
    [InlineData("{}", "application/json", 400, "VALIDATION_FAILED")]
    [InlineData("{}", "text/plain", 415, "UNSUPPORTED_MEDIA_TYPE")]
    [InlineData("{\"displayName\":\"  \",\"email\":\"invalid\",\"password\":\"short\"}", "application/json", 400, "VALIDATION_FAILED")]
    [InlineData("{\"displayName\":42}", "application/json", 400, "VALIDATION_FAILED")]
    public async Task Rejects_invalid_request(string body, string mediaType, int status, string code)
    {
        using var client = await CreateClientAsync();
        using var response = await client.PostAsync(Path, new StringContent(body, Encoding.UTF8, mediaType));
        var problem = await AssertProblemAsync(response, status, code);
        if ((body is "{}" && status == 400) || body.Contains("\"invalid\""))
        {
            var errors = problem.GetProperty("errors");
            foreach (var field in new[] { "displayName", "email", "password" })
            {
                Assert.False(string.IsNullOrWhiteSpace(errors.GetProperty(field)[0].GetString()));
            }
        }
    }

    [Fact]
    public async Task Rejects_oversized_requests_and_requires_antiforgery()
    {
        using var client = await CreateClientAsync();
        using var oversized = await client.PostAsJsonAsync(Path, new { password = new string('x', 8192) });
        await AssertProblemAsync(oversized, 413, "REQUEST_TOO_LARGE");

        using var noToken = factory.CreateAnonymousClient();
        using var unprotected = await RegisterAsync(noToken, NewEmail(), TestPassword());
        await AssertProblemAsync(unprotected, 403, "ANTIFORGERY_INVALID");
    }

    [Fact]
    public async Task Plain_http_is_refused_before_registration()
    {
        using var client = await CreateClientAsync();
        var email = NewEmail();
        using var response = await client.PostAsJsonAsync($"http://localhost{Path}",
            new { displayName = "Test Name", email, password = TestPassword() });
        var problem = await AssertProblemAsync(response, 400, "VALIDATION_FAILED");
        Assert.Equal("HTTPS is required", problem.GetProperty("title").GetString());
        Assert.Null(response.Headers.Location);
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(email));
    }

    [Fact]
    public async Task Duplicate_is_neutral_and_original_credentials_are_preserved()
    {
        using var client = await CreateClientAsync();
        var email = NewEmail();
        var password = $" {TestPassword()} ";
        using var first = await RegisterAsync(client, email, password);
        using var duplicate = await RegisterAsync(client, $" {email.ToUpperInvariant()} ", TestPassword(), "Different Name");
        Assert.Equal(await AssertAcknowledgmentAsync(first), await AssertAcknowledgmentAsync(duplicate));

        using var invalidDuplicate = await RegisterAsync(client, email, "too short");
        await AssertProblemAsync(invalidDuplicate, 400, "VALIDATION_FAILED");

        var otherEmail = NewEmail();
        using var another = await RegisterAsync(client, otherEmail, password);
        await AssertAcknowledgmentAsync(another);

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var account = await database.Users.SingleAsync(user => user.NormalizedEmail == email.ToUpperInvariant());
        var other = await users.FindByEmailAsync(otherEmail);
        Assert.NotNull(other);
        Assert.Equal("Test Name", account.DisplayName);
        Assert.Equal(email, account.Email);
        Assert.False(account.EmailConfirmed);
        Assert.NotNull(account.PasswordHash);
        Assert.NotEqual(password, account.PasswordHash);
        Assert.NotEqual(account.PasswordHash, other.PasswordHash);
        Assert.True(await users.CheckPasswordAsync(account, password));
        Assert.False(await users.CheckPasswordAsync(account, password.Trim()));
        Assert.DoesNotContain(factory.Diagnostics, message => message.Contains(password, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Concurrent_normalized_duplicates_create_exactly_one_account()
    {
        var barrier = new ConcurrentInserts();
        using var concurrentFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(barrier))));
        using var client = await AddTokenAsync(concurrentFactory.CreateClient(ClientOptions()));
        using var otherClient = await AddTokenAsync(concurrentFactory.CreateClient(ClientOptions()));
        var email = NewEmail();
        var firstPassword = TestPassword();
        var secondPassword = TestPassword();
        var responses = await Task.WhenAll(
            RegisterAsync(client, email, firstPassword),
            RegisterAsync(otherClient, $" {email.ToUpperInvariant()} ", secondPassword));
        using var first = responses[0];
        using var second = responses[1];
        Assert.Equal(await AssertAcknowledgmentAsync(first), await AssertAcknowledgmentAsync(second));

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var account = await database.Users.SingleAsync(user => user.NormalizedEmail == email.ToUpperInvariant());
        Assert.NotEqual(await users.CheckPasswordAsync(account, firstPassword),
            await users.CheckPasswordAsync(account, secondPassword));
        Assert.DoesNotContain(factory.Diagnostics, message => message.Contains(email, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(14, 400)]
    [InlineData(15, 200)]
    [InlineData(64, 200)]
    [InlineData(128, 200)]
    [InlineData(129, 400)]
    public async Task Applies_password_length_to_public_requests(int length, int status)
    {
        using var client = await CreateClientAsync();
        var email = NewEmail();
        var password = $" {new string('ø', length - 2)} ";
        using var response = await RegisterAsync(client, email, password);
        if (status == 200)
        {
            await AssertAcknowledgmentAsync(response);
        }
        else
        {
            var problem = await AssertProblemAsync(response, status, "VALIDATION_FAILED");
            Assert.True(problem.GetProperty("errors").TryGetProperty("password", out _));
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Equal(status == 200, (await users.FindByEmailAsync(email)) is not null);
    }

    [Fact]
    public async Task Rejects_length_eligible_screened_password()
    {
        using var client = await CreateClientAsync();
        const string screened = "123456789012345";
        var screenedEmail = NewEmail();
        using var rejected = await RegisterAsync(client, screenedEmail, screened);
        var rejectedProblem = await AssertProblemAsync(rejected, 400, "VALIDATION_FAILED");
        Assert.Contains("Choose a different password", rejectedProblem.GetProperty("errors").GetProperty("password")[0].GetString());
        Assert.DoesNotContain(screened, rejectedProblem.GetRawText());

        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(screenedEmail));
    }

    [Fact]
    public async Task Failed_write_returns_sanitized_retry_without_creating_an_account()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await database.Database.ExecuteSqlRawAsync("""
            ALTER TABLE AspNetUsers ADD CONSTRAINT CK_RegistrationTest_FailedWrite
            CHECK (Email NOT LIKE 'blocked-write-%')
            """);
        try
        {
            using var client = await CreateClientAsync();
            var email = $"blocked-write-{NewEmail()}";
            var password = TestPassword();
            using var response = await RegisterAsync(client, email, password);
            var problem = await AssertProblemAsync(response, 503, "RETRY_LATER");
            Assert.Equal("Please try again.", problem.GetProperty("detail").GetString());
            Assert.DoesNotContain(email, problem.GetRawText());
            Assert.DoesNotContain(password, problem.GetRawText());
            Assert.DoesNotContain("CK_RegistrationTest_FailedWrite", problem.GetRawText());
            Assert.DoesNotContain(factory.Diagnostics, message => message.Contains(password, StringComparison.Ordinal));
            Assert.DoesNotContain(factory.Diagnostics, message => message.Contains("CK_RegistrationTest_FailedWrite"));
            Assert.False(await database.Users.AnyAsync(user => user.Email == email));
        }
        finally
        {
            await database.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers DROP CONSTRAINT CK_RegistrationTest_FailedWrite");
        }
    }

    [Fact]
    public async Task Unavailable_screening_returns_sanitized_retry_without_creating_an_account()
    {
        using var unavailableFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Replace(ServiceDescriptor.Singleton(new PasswordPolicy(null)))));
        using var client = await AddTokenAsync(unavailableFactory.CreateClient(ClientOptions()));
        var email = NewEmail();
        var password = TestPassword();
        using var response = await RegisterAsync(client, email, password);
        var problem = await AssertProblemAsync(response, 503, "RETRY_LATER");
        Assert.Equal("Please try again.", problem.GetProperty("detail").GetString());
        Assert.DoesNotContain(password, problem.GetRawText());
        Assert.DoesNotContain(factory.Diagnostics, message => message.Contains(password, StringComparison.Ordinal));
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(email));
    }

    private static async Task<string> AssertAcknowledgmentAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Null(response.Headers.Location);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("{\"message\":\"You can continue to sign in.\",\"next\":\"/sign-in\"}", body);
        return body;
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, problem.GetProperty("code").GetString());
        return problem;
    }

    private Task<HttpClient> CreateClientAsync() => AddTokenAsync(factory.CreateAnonymousClient());

    private static WebApplicationFactoryClientOptions ClientOptions() =>
        new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false };

    private static async Task<HttpClient> AddTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        client.DefaultRequestHeaders.Add("X-CSRF-Token", token.GetProperty("requestToken").GetString());
        return client;
    }

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string password,
        string displayName = " Test Name ") =>
        client.PostAsJsonAsync(Path, new { displayName, email, password });

    private static string NewEmail() => $"registration-{Guid.NewGuid():N}@example.invalid";

    private static string TestPassword() => $"sample {Guid.NewGuid():N}";

    private sealed class ConcurrentInserts : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _bothReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _arrived) == 2)
            {
                _bothReady.SetResult();
            }
            await _bothReady.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return result;
        }
    }
}
