using System.Globalization;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CivicPulse.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the real API pipeline (middleware, authentication, authorization, rate limiting, SignalR, static files)
/// against a private in-memory SQLite database. PostgreSQL is not required to run the integration suite; the
/// production Npgsql provider and migrations are exercised separately by the deployment workflow.
/// </summary>
public class CivicPulseApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@civicpulse.test";
    public const string AdminPassword = "Adm1n#TestPass!2026";

    private readonly string _environment;
    private readonly int _authPermitsPerMinute;
    private readonly Dictionary<string, string?> _overrides;
    private SqliteConnection? _connection;

    public CivicPulseApiFactory()
        : this("Development", authPermitsPerMinute: 100_000, overrides: null)
    {
    }

    protected CivicPulseApiFactory(string environment, int authPermitsPerMinute, IDictionary<string, string?>? overrides = null)
    {
        _environment = environment;
        _authPermitsPerMinute = authPermitsPerMinute;
        _overrides = overrides is null ? [] : new Dictionary<string, string?>(overrides);
    }

    /// <summary>Dedicated on-disk upload root so tests never touch the developer's real uploads folder.</summary>
    public string UploadRoot { get; } = Path.Combine(Path.GetTempPath(), "civicpulse-integration-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);

        var settings = new Dictionary<string, string?>
        {
                // Syntactically valid, never connected to: the DbContext is swapped for SQLite below.
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=civicpulse_tests;Username=postgres;Password=postgres",
                ["Jwt:Issuer"] = "CivicPulse",
                ["Jwt:Audience"] = "CivicPulse.Client",
                ["Jwt:SigningKey"] = "integration-test-signing-key-4f8a2c9e1b7d6053a9e2c4b8d6f1a3c5",
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Jwt:RefreshTokenDays"] = "7",
                ["Jwt:RefreshTokenCookieName"] = "civicpulse_rt",
                ["RateLimiting:AuthPermitsPerMinute"] = _authPermitsPerMinute.ToString(CultureInfo.InvariantCulture),
                ["Storage:UploadPath"] = UploadRoot,
                ["Storage:RequestPath"] = "/uploads",
                ["Email:Host"] = "",
                ["Email:FromAddress"] = "no-reply@civicpulse.test",
                ["App:ClientUrl"] = "http://localhost:5173",
                ["Cors:AllowedOrigins:0"] = "http://localhost:5173",
                ["Cors:AllowedOrigins:1"] = "https://client.civicpulse.test",
                ["Seed:AdminEmail"] = AdminEmail,
                ["Seed:AdminPassword"] = AdminPassword,
                ["Database:SkipInitialization"] = "false",
            ["ReverseProxy:Enabled"] = "false"
        };

        foreach (var (key, value) in _overrides)
        {
            settings[key] = value;
        }

        // Host settings are visible to builder.Configuration while Program.cs is still running (before Build()),
        // which is where JWT and DbContext options are read. In-memory app configuration is added as well so values
        // remain available after the host is built.
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));

        builder.ConfigureServices(services =>
        {
            // Remove every Npgsql registration for AppDbContext, including EF Core's options-configuration actions.
            var registrations = services
                .Where(descriptor => IsNpgsqlRegistration(descriptor.ServiceType))
                .ToList();

            foreach (var registration in registrations)
            {
                services.Remove(registration);
            }

            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));
            services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        });
    }

    private static bool IsNpgsqlRegistration(Type serviceType)
    {
        if (serviceType == typeof(AppDbContext) || serviceType == typeof(IAppDbContext))
        {
            return true;
        }

        if (serviceType == typeof(DbContextOptions<AppDbContext>) || serviceType == typeof(DbContextOptions))
        {
            return true;
        }

        if (serviceType.IsGenericType)
        {
            var definition = serviceType.GetGenericTypeDefinition();
            var arguments = serviceType.GetGenericArguments();

            // IDbContextOptionsConfiguration<AppDbContext> (EF Core 9+) and the Npgsql-specific options extension.
            if (definition.Name == "IDbContextOptionsConfiguration`1" && arguments.Length == 1 && arguments[0] == typeof(AppDbContext))
            {
                return true;
            }

            if (arguments.Contains(typeof(AppDbContext)) || definition.FullName?.StartsWith("Npgsql.", StringComparison.Ordinal) == true)
            {
                return true;
            }
        }

        return serviceType.Namespace?.StartsWith("Npgsql", StringComparison.Ordinal) == true;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
        {
            return;
        }

        _connection?.Dispose();
        try
        {
            if (Directory.Exists(UploadRoot))
            {
                Directory.Delete(UploadRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of the temporary upload directory.
        }
    }
}

/// <summary>Production-like environment (no Swagger, reset links never surfaced in API responses).</summary>
public sealed class ProductionApiFactory() : CivicPulseApiFactory("Production", 100_000);

/// <summary>Tiny auth rate limit so the 429 behaviour can be asserted quickly.</summary>
public sealed class RateLimitedApiFactory() : CivicPulseApiFactory("Development", authPermitsPerMinute: 3);
