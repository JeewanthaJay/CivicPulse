using CivicPulse.Application.Common.Configuration;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Domain.Entities;
using CivicPulse.Infrastructure.Email;
using CivicPulse.Infrastructure.Persistence;
using CivicPulse.Infrastructure.Security;
using CivicPulse.Infrastructure.Settings;
using CivicPulse.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CivicPulse.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not configured. Set it via environment variables or user secrets.");
        }

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.AddSingleton(TimeProvider.System);
        services.AddMemoryCache();

        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IFileStorage, LocalFileStorage>();
        // Prefer the HTTPS transactional email API (Resend) when configured; otherwise fall back to SMTP.
        services.AddScoped<IEmailService>(provider =>
        {
            var emailOptions = provider.GetRequiredService<IOptions<EmailOptions>>();
            var environment = provider.GetRequiredService<IHostEnvironment>();
            return !string.IsNullOrWhiteSpace(emailOptions.Value.Resend.ApiKey)
                ? new ResendEmailService(emailOptions, environment, provider.GetRequiredService<ILogger<ResendEmailService>>())
                : new SmtpEmailService(emailOptions, environment, provider.GetRequiredService<ILogger<SmtpEmailService>>());
        });
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IReferenceNumberGenerator, ReferenceNumberGenerator>();
        services.AddScoped<DatabaseInitializer>();

        return services;
    }
}
