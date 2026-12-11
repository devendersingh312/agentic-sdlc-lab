using System.Collections.Concurrent;
using System.Security.Cryptography;
using DocFlow.Api.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DocFlow.Api.Tests.Integration;

public sealed class AuthApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _databaseName = $"DocFlowTest_{Guid.NewGuid():N}";
    private readonly string _throttleKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private readonly CapturedLoggerProvider _logs = new();
    private bool _migrationStarted;

    public FakeTimeProvider Clock { get; } = new();

    public IReadOnlyCollection<string> Diagnostics => _logs.Messages.ToArray();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((context, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:DocFlow"] = CreateIsolatedConnectionString(context.HostingEnvironment.ContentRootPath),
                ["Auth:ThrottleKey"] = _throttleKey,
            }));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.Configure<KeyManagementOptions>(options => options.AutoGenerateKeys = false);
        });
        builder.ConfigureLogging(logging => logging.AddProvider(_logs));
    }

    public HttpClient CreateAnonymousClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    });

    public async Task<(Guid Id, string Email, string Password)> SeedUnconfirmedAccountAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"test-{Guid.NewGuid():N}@example.invalid";
        var password = $"Test_Aa1_{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
        var user = new ApplicationUser { UserName = email, Email = email, DisplayName = "Test user" };

        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("The fixture could not seed its test account.");
        }

        return (user.Id, email, password);
    }

    async Task IAsyncLifetime.InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        _migrationStarted = true;
        await database.Database.MigrateAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    public override async ValueTask DisposeAsync()
    {
        try
        {
            if (_migrationStarted)
            {
                _migrationStarted = false;
                await using var scope = Services.CreateAsyncScope();
                var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await database.Database.EnsureDeletedAsync();
            }
        }
        finally
        {
            await base.DisposeAsync();
        }
    }

    private string CreateIsolatedConnectionString(string contentRoot)
    {
        var provisioningConnection = Environment.GetEnvironmentVariable("DOCFLOW_TEST_SQL_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(provisioningConnection))
        {
            using var developmentSettings = new ConfigurationManager();
            developmentSettings.SetBasePath(contentRoot)
                .AddJsonFile("appsettings.Development.json", optional: true);
            provisioningConnection = developmentSettings.GetConnectionString("DocFlow");
        }

        if (string.IsNullOrWhiteSpace(provisioningConnection))
        {
            throw new InvalidOperationException(
                "Set ConnectionStrings:DocFlow in the API's appsettings.Development.json or set DOCFLOW_TEST_SQL_CONNECTION_STRING to run SQL integration tests.");
        }

        var builder = new SqlConnectionStringBuilder(provisioningConnection);
        if (!string.IsNullOrWhiteSpace(builder.AttachDBFilename))
        {
            throw new InvalidOperationException("SQL integration tests require a server connection without AttachDBFilename.");
        }

        builder.InitialCatalog = _databaseName;
        return builder.ConnectionString;
    }

    private sealed class CapturedLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturedLogger(Messages);

        public void Dispose() { }

        private sealed class CapturedLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                messages.Enqueue(formatter(state, exception));
            }
        }
    }
}
