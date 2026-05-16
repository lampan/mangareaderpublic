using System.Net;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    public class TypeScriptClientControllerAuthTests : AuthenticationIntegrationTestBase
    {
        private AuthTestHelper? _authHelper;

        public TypeScriptClientControllerAuthTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _authHelper = new AuthTestHelper(Client!);
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);
        }

        [Fact]
        public async Task RegenerateTypeScriptClient_WithoutToken_ShouldReturnUnauthorized()
        {
            // Arrange
            Client!.DefaultRequestHeaders.Authorization = null;

            // Act
            var response = await Client.PostAsync("/api/TypeScriptClient/regenerate", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task RegenerateTypeScriptClient_WithUserToken_ShouldReturnForbidden()
        {
            // Arrange
            _authHelper!.ClearAuthToken();
            var (_, tokens) = await _authHelper.RegisterAndLoginAsync();
            _authHelper.SetAuthToken(tokens.AccessToken!);

            // Act
            var response = await Client!.PostAsync("/api/TypeScriptClient/regenerate", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task RegenerateTypeScriptClient_WithAdminToken_ShouldNotReturnAuthErrors()
        {
            // Arrange
            _authHelper!.ClearAuthToken();
            var adminTokens = await _authHelper.LoginAsync("admin@test.com", "AdminUser123!");
            _authHelper.SetAuthToken(adminTokens.AccessToken!);

            // Act
            var response = await Client!.PostAsync("/api/TypeScriptClient/regenerate", null);

            // Assert
            response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
            response.StatusCode.Should().NotBe(HttpStatusCode.Forbidden);
        }
    }
}

