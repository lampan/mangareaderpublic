using MangaReaderAPI.Data.Models;
using Microsoft.AspNetCore.Identity;

namespace MangaReaderAPI.Services;

public static class AdminUserInitializer
{
    /// <summary>
    /// Role hierarchy levels for permission checks
    /// Admin = 4, Mod = 3, Editor = 2, User = 1
    /// </summary>
    private static readonly string[] AllRoles = ["Admin", "Mod", "Editor", "User"];

    private const string DevelopmentDefaultEmail = "admin@example.com";
    private const string DevelopmentDefaultPassword = "SecurePassword123!";

    public static async Task EnsureAdminUserCreated(
        UserManager<User> userManager,
        RoleManager<IdentityRole> roleManager,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var adminEmail = configuration["Admin:Email"];
        var adminPassword = configuration["Admin:Password"];

        // Treat the placeholder values from appsettings.json as "not configured" so
        // production environments can't accidentally ship with a known credential.
        if (IsUnsetOrPlaceholder(adminEmail)) adminEmail = null;
        if (IsUnsetOrPlaceholder(adminPassword)) adminPassword = null;

        if (adminEmail is null || adminPassword is null)
        {
            if (environment.IsDevelopment())
            {
                adminEmail ??= DevelopmentDefaultEmail;
                adminPassword ??= DevelopmentDefaultPassword;
            }
            else
            {
                throw new InvalidOperationException(
                    "Admin:Email and Admin:Password must be configured (e.g., via ADMIN_EMAIL / ADMIN_PASSWORD environment variables) outside Development.");
            }
        }

        // Ensure all roles exist
        await EnsureRolesCreated(roleManager);

        // Ensure the Admin user exists
        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser == null)
        {
            adminUser = new User { UserName = adminEmail, Email = adminEmail };
            var createResult = await userManager.CreateAsync(adminUser, adminPassword);

            if (createResult.Succeeded)
            {
                // Add the Admin role to the user
                await userManager.AddToRoleAsync(adminUser, "Admin");
            }
        }
        else
        {
            // Ensure the user is in the Admin role
            if (!await userManager.IsInRoleAsync(adminUser, "Admin"))
            {
                await userManager.AddToRoleAsync(adminUser, "Admin");
            }
        }
    }

    private static bool IsUnsetOrPlaceholder(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.StartsWith('<');

    /// <summary>
    /// Ensures all application roles exist in the database
    /// </summary>
    public static async Task EnsureRolesCreated(RoleManager<IdentityRole> roleManager)
    {
        foreach (var roleName in AllRoles)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole(roleName));
            }
        }
    }
}