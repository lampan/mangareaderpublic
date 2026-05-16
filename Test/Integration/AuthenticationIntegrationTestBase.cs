using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Test.Models;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    /// <summary>
    /// Base class for authentication integration tests that sets up Identity and JWT services
    /// </summary>
    public abstract class AuthenticationIntegrationTestBase : IntegrationTestBase
    {
        protected UserManager<User> UserManager { get; private set; } = null!;
        protected RoleManager<IdentityRole> RoleManager { get; private set; } = null!;
        protected IConfiguration Configuration { get; private set; } = null!;

        private static readonly string[] _adminUserRoles = ["Admin", "User"];

        protected AuthenticationIntegrationTestBase(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            // Get services from the service provider
            if (Factory != null)
            {
                var scope = Factory.Services.CreateScope();
                UserManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
                RoleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                Configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
            }
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            base.ConfigureServices(services);

            // Check if Identity services are already registered
            if (!services.Any(sd => sd.ServiceType == typeof(UserManager<User>)))
            {
                // Add Identity services
                services.AddIdentity<User, IdentityRole>()
                    .AddEntityFrameworkStores<AppDbContext>()
                    .AddDefaultTokenProviders();
            }

            // Add JWT configuration
            services.Configure<JWT>(options =>
            {
                options.Secret = "JWTAuthenticationSecuredMangaReaderV3SecretKeyForTesting";
                options.ValidIssuer = "http://localhost:5000";
                options.ValidAudience = "http://localhost:4200";
                options.TokenValidityInMinutes = 60;
                options.RefreshTokenValidityInDays = 7;
            });

            // Add JWT service if not already registered
            if (!services.Any(sd => sd.ServiceType == typeof(MangaReaderAPI.Services.Interfaces.IJwtService)))
            {
                services.AddScoped<MangaReaderAPI.Services.Interfaces.IJwtService, MangaReaderAPI.Services.JwtService>();
            }
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);

            Output.WriteLine("Seeding database with roles and users");

            try
            {
                // Check if Factory is available
                if (Factory == null)
                {
                    Output.WriteLine("Factory is null, skipping user and role seeding");
                    return;
                }

                // Create a scope to resolve services
                using var serviceScope = Factory.Services.CreateScope();
                var serviceProvider = serviceScope.ServiceProvider;

                // Check if Identity services are available
                var userManager = serviceProvider.GetService<UserManager<User>>();
                var roleManager = serviceProvider.GetService<RoleManager<IdentityRole>>();

                if (userManager == null || roleManager == null)
                {
                    Output.WriteLine("Identity services are not available, skipping user and role seeding");
                    return;
                }

                // Create roles
                await CreateRoleIfNotExists(roleManager, "Admin");
                await CreateRoleIfNotExists(roleManager, "User");

                // Create test admin user
                await CreateUserIfNotExists(
                    userManager,
                    "admin@test.com",
                    "AdminUser",
                    "AdminUser123!",
                    _adminUserRoles
                );

                Output.WriteLine("Database seeding completed successfully");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error seeding database: {ex.Message}");
                if (ex.InnerException != null)
                {
                    Output.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                Output.WriteLine(ex.StackTrace);
                // Don't rethrow to allow tests to continue
            }
        }

        private static async Task CreateRoleIfNotExists(RoleManager<IdentityRole> roleManager, string roleName)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(roleName));
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException($"Failed to create role {roleName}: {string.Join(", ", result.Errors.Select(e => e.Description))}");
                }
            }
        }

        private static async Task CreateUserIfNotExists(
            UserManager<User> userManager,
            string email,
            string username,
            string password,
            string[] roles)
        {
            var user = await userManager.FindByEmailAsync(email);

            if (user == null)
            {
                user = new User
                {
                    UserName = username,
                    Email = email,
                    EmailConfirmed = true
                };

                var result = await userManager.CreateAsync(user, password);

                if (result.Succeeded)
                {
                    foreach (var role in roles)
                    {
                        var roleResult = await userManager.AddToRoleAsync(user, role);
                        if (!roleResult.Succeeded)
                        {
                            throw new InvalidOperationException($"Failed to add user to role {role}: {string.Join(", ", roleResult.Errors.Select(e => e.Description))}");
                        }
                    }
                }
                else
                {
                    throw new InvalidOperationException($"Failed to create user {username}: {string.Join(", ", result.Errors.Select(e => e.Description))}");
                }
            }
        }

        public override async Task InitializeAsync()
        {
            Output.WriteLine("Starting initialization of AuthenticationIntegrationTestBase");

            try
            {
                // Set a timeout for container startup
                var timeoutTask = Task.Delay(TimeSpan.FromMinutes(2));
                var initTask = base.InitializeAsync();

                var completedTask = await Task.WhenAny(initTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    throw new TimeoutException("Container startup timed out after 2 minutes");
                }

                await initTask; // Ensure any exceptions are propagated

                Output.WriteLine("AuthenticationIntegrationTestBase initialization completed successfully");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error during initialization: {ex.Message}");
                throw;
            }
        }

        public override async Task DisposeAsync()
        {
            Output.WriteLine("Disposing AuthenticationIntegrationTestBase");

            try
            {
                await base.DisposeAsync();
                Output.WriteLine("AuthenticationIntegrationTestBase disposed successfully");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error during disposal: {ex.Message}");
                // Don't rethrow to ensure cleanup continues
            }
        }
    }
}
