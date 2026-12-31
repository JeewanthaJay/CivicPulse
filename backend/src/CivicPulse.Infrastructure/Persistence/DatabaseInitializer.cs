using CivicPulse.Domain.Constants;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CivicPulse.Infrastructure.Persistence;

/// <summary>
/// Applies database migrations and seeds baseline data (roles, departments, categories, system settings and
/// an optional bootstrap administrator supplied through configuration). Safe to run on every startup.
/// </summary>
public sealed class DatabaseInitializer(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger)
{
    private static readonly (string Name, string Code, string Description, string Email, string Phone)[] DefaultDepartments =
    [
        ("Public Works & Roads", "PWD", "Road maintenance, potholes and public infrastructure repairs.", "publicworks@civicpulse.local", "+94 11 200 1001"),
        ("Street Lighting & Electrical", "ELEC", "Street lights, traffic signals and public electrical faults.", "lighting@civicpulse.local", "+94 11 200 1002"),
        ("Waste Management", "WASTE", "Garbage collection, illegal dumping and cleanliness.", "waste@civicpulse.local", "+94 11 200 1003"),
        ("Water & Drainage", "WATER", "Water supply interruptions, leaks, drains and flooding.", "water@civicpulse.local", "+94 11 200 1004"),
        ("Parks & Public Property", "PARKS", "Public buildings, parks, playgrounds and community property.", "parks@civicpulse.local", "+94 11 200 1005")
    ];

    private static readonly (string Name, string Description)[] DefaultCategories =
    [
        ("Roads & Potholes", "Potholes, broken pavements, damaged road surfaces and road markings."),
        ("Street Lighting", "Broken or flickering street lights, dark lanes and traffic signal faults."),
        ("Waste Management", "Missed garbage collection, overflowing bins and illegal dumping."),
        ("Drainage & Flooding", "Blocked drains, open manholes, waterlogging and flood risks."),
        ("Water Supply", "Leaks, low pressure, contaminated or interrupted water supply."),
        ("Public Property Damage", "Damaged public buildings, benches, playgrounds, signs and bus stops."),
        ("Other Community Issues", "Any other maintenance issue affecting the community.")
    ];

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var timeProvider = services.GetRequiredService<TimeProvider>();

        if (db.Database.IsNpgsql())
        {
            logger.LogInformation("Applying database migrations...");
            await db.Database.MigrateAsync(cancellationToken);
        }
        else
        {
            await db.Database.EnsureCreatedAsync(cancellationToken);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;

        await SeedRolesAsync(roleManager);
        await SeedDepartmentsAsync(db, now, cancellationToken);
        await SeedCategoriesAsync(db, now, cancellationToken);
        await SeedSettingsAsync(db, now, cancellationToken);
        await SeedAdministratorAsync(userManager, now);

        logger.LogInformation("Database initialization completed.");
    }

    private async Task SeedRolesAsync(RoleManager<IdentityRole<Guid>> roleManager)
    {
        foreach (var roleName in AppRoles.All)
        {
            if (await roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = roleName });
            if (!result.Succeeded)
            {
                logger.LogError("Failed to create role {Role}: {Errors}", roleName, string.Join("; ", result.Errors.Select(error => error.Description)));
                continue;
            }

            logger.LogInformation("Seeded role {Role}.", roleName);
        }
    }

    private async Task SeedDepartmentsAsync(AppDbContext db, DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (await db.Departments.AnyAsync(cancellationToken))
        {
            return;
        }

        foreach (var department in DefaultDepartments)
        {
            db.Departments.Add(Department.Create(department.Name, department.Code, department.Description, department.Email, department.Phone, nowUtc));
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded {Count} default departments.", DefaultDepartments.Length);
    }

    private async Task SeedCategoriesAsync(AppDbContext db, DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (await db.Categories.AnyAsync(cancellationToken))
        {
            return;
        }

        foreach (var category in DefaultCategories)
        {
            db.Categories.Add(IssueCategory.Create(category.Name, category.Description, nowUtc));
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded {Count} default issue categories.", DefaultCategories.Length);
    }

    private async Task SeedSettingsAsync(AppDbContext db, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var existingKeys = await db.SystemSettings.Select(setting => setting.Key).ToListAsync(cancellationToken);
        var added = false;

        foreach (var definition in SystemSettingKeys.Definitions.Where(definition => !existingKeys.Contains(definition.Key)))
        {
            db.SystemSettings.Add(SystemSetting.Create(definition.Key, definition.DefaultValue, definition.Description, nowUtc));
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Seeded default system settings.");
        }
    }

    private async Task SeedAdministratorAsync(UserManager<ApplicationUser> userManager, DateTime nowUtc)
    {
        var adminEmail = configuration["Seed:AdminEmail"];
        var adminPassword = configuration["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            logger.LogInformation("Bootstrap administrator seeding skipped (Seed:AdminEmail / Seed:AdminPassword are not configured).");
            return;
        }

        var user = await userManager.FindByEmailAsync(adminEmail.Trim().ToLowerInvariant());
        if (user is not null)
        {
            return;
        }

        var admin = new ApplicationUser
        {
            Email = adminEmail.Trim(),
            UserName = adminEmail.Trim(),
            EmailConfirmed = true,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        admin.SetProfile("System", "Administrator");

        var createResult = await userManager.CreateAsync(admin, adminPassword);
        if (!createResult.Succeeded)
        {
            logger.LogError(
                "Bootstrap administrator could not be created: {Errors}",
                string.Join("; ", createResult.Errors.Select(error => error.Description)));
            return;
        }

        var roleResult = await userManager.AddToRoleAsync(admin, AppRoles.Admin);
        if (!roleResult.Succeeded)
        {
            logger.LogError(
                "Bootstrap administrator was created but the Admin role could not be assigned: {Errors}",
                string.Join("; ", roleResult.Errors.Select(error => error.Description)));
            return;
        }

        logger.LogInformation("Bootstrap administrator account created for {Email}.", admin.Email);
    }
}
