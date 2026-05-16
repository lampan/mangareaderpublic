using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    public class AuthenticationIntegrationTests : AuthenticationIntegrationTestBase
    {
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public AuthenticationIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            // Constructor is now empty as we're seeding users in the SeedDatabase method
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);

            Output.WriteLine("Seeding database with roles and users");

            try
            {
                // Create roles if they don't exist
                using var serviceScope = Factory!.Services.CreateScope();
                var roleManager = serviceScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                var userManager = serviceScope.ServiceProvider.GetRequiredService<UserManager<User>>();

                // Create roles
                await CreateRoleIfNotExists(roleManager, "Admin");
                await CreateRoleIfNotExists(roleManager, "User");

                // Create test admin user
                await CreateUserIfNotExists(
                    userManager,
                    "admin@test.com",
                    "AdminUser",
                    "AdminUser123!",
                    new[] { "Admin", "User" }
                );

                Output.WriteLine("Database seeding completed successfully");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error seeding database: {ex.Message}");
                throw;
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

        [Fact]
        public async Task Register_Login_GetUserInfo_Flow_ShouldSucceed()
        {
            Output.WriteLine("Starting Register_Login_GetUserInfo_Flow_ShouldSucceed test");

            // Arrange - Create a unique user for this test
            var uniqueId = Guid.NewGuid().ToString("N");
            var registerModel = new Registration
            {
                Email = $"test.{uniqueId}@example.com",
                Username = $"testuser_{uniqueId}",
                Password = "Password123!",
                ConfirmPassword = "Password123!"
            };

            // Act 1 - Register
            Output.WriteLine("Registering user");
            var registerResponse = await Client!.PostAsJsonAsync("/api/Auth/register", registerModel);

            // Assert 1 - Registration successful
            registerResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var registerContent = await registerResponse.Content.ReadAsStringAsync();
            registerContent.Should().Contain("User registered successfully");
            Output.WriteLine("Registration successful");

            // Act 2 - Login
            Output.WriteLine("Logging in");
            var loginModel = new Login
            {
                Email = registerModel.Email,
                Password = registerModel.Password
            };
            var loginResponse = await Client!.PostAsJsonAsync("/api/Auth/login", loginModel);

            // Assert 2 - Login successful and returns tokens
            loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var tokenResponse = await loginResponse.Content.ReadFromJsonAsync<TokenResponse>(_jsonOptions);

            tokenResponse.Should().NotBeNull();
            tokenResponse!.AccessToken.Should().NotBeNullOrEmpty();
            tokenResponse.RefreshToken.Should().NotBeNullOrEmpty();
            tokenResponse.Email.Should().Be(registerModel.Email);
            tokenResponse.Username.Should().Be(registerModel.Username);
            tokenResponse.Roles.Should().Contain("User");
            Output.WriteLine("Login successful");

            // Act 3 - Get user info with token
            Output.WriteLine("Getting user info");
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenResponse.AccessToken);
            var userInfoResponse = await Client.GetAsync("/api/Auth/me");

            // Assert 3 - User info retrieved successfully
            userInfoResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var userInfo = await userInfoResponse.Content.ReadFromJsonAsync<UserDTO>(_jsonOptions);
            userInfo.Should().NotBeNull();
            userInfo!.Email.Should().Be(registerModel.Email);
            userInfo.Username.Should().Be(registerModel.Username);
            userInfo.Roles.Should().Contain("User");
            Output.WriteLine("User info retrieved successfully");

            // Act 4 - Refresh token
            Output.WriteLine("Refreshing token");
            var refreshModel = new TokenRefresh
            {
                AccessToken = tokenResponse.AccessToken,
                RefreshToken = tokenResponse.RefreshToken
            };
            var refreshResponse = await Client.PostAsJsonAsync("/api/Auth/refresh-token", refreshModel);

            // Assert 4 - Token refreshed successfully
            refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var newTokenResponse = await refreshResponse.Content.ReadFromJsonAsync<TokenResponse>(_jsonOptions);
            newTokenResponse.Should().NotBeNull();
            newTokenResponse!.AccessToken.Should().NotBeNullOrEmpty();
            newTokenResponse.RefreshToken.Should().NotBeNullOrEmpty();
            newTokenResponse.AccessToken.Should().NotBe(tokenResponse.AccessToken);
            newTokenResponse.RefreshToken.Should().NotBe(tokenResponse.RefreshToken);
            Output.WriteLine("Token refreshed successfully");

            // Act 5 - Revoke token
            Output.WriteLine("Revoking token");
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newTokenResponse.AccessToken);
            var revokeResponse = await Client.PostAsync("/api/Auth/revoke", null);

            // Assert 5 - Token revoked successfully
            revokeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var revokeContent = await revokeResponse.Content.ReadAsStringAsync();
            revokeContent.Should().Contain("Token revoked successfully");
            Output.WriteLine("Token revoked successfully");

            // Act 6 - Try to use the old refresh token (should fail)
            Output.WriteLine("Testing revoked token");
            var oldRefreshModel = new TokenRefresh
            {
                AccessToken = newTokenResponse.AccessToken,
                RefreshToken = newTokenResponse.RefreshToken
            };
            var failedRefreshResponse = await Client.PostAsJsonAsync("/api/Auth/refresh-token", oldRefreshModel);

            // Assert 6 - Refresh token is no longer valid
            failedRefreshResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            Output.WriteLine("Revoked token test successful");

            Output.WriteLine("Test completed successfully");
        }

        [Fact]
        public async Task Register_WithExistingEmail_ShouldFail()
        {
            // Arrange
            var registerModel = new Registration
            {
                Email = "admin@test.com", // This email is already used in the seed data
                Username = "newuser",
                Password = "Password123!",
                ConfirmPassword = "Password123!"
            };

            // Act
            var response = await Client!.PostAsJsonAsync("/api/Auth/register", registerModel);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var content = await response.Content.ReadAsStringAsync();
            content.Should().Contain("Registration failed");
        }

        [Fact]
        public async Task Login_WithInvalidCredentials_ShouldFail()
        {
            // Arrange
            var loginModel = new Login
            {
                Email = "admin@test.com",
                Password = "WrongPassword123!"
            };

            // Act
            var response = await Client!.PostAsJsonAsync("/api/Auth/login", loginModel);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            var content = await response.Content.ReadAsStringAsync();
            content.Should().Contain("Invalid email or password");
        }

        [Fact]
        public async Task AccessProtectedEndpoint_WithoutToken_ShouldFail()
        {
            // Act
            var response = await Client!.GetAsync("/api/Auth/me");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }
}

