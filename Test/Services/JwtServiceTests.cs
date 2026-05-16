using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Moq;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class JwtServiceTests
    {
        private readonly Mock<IConfiguration> _mockConfiguration;
        private readonly Mock<UserManager<User>> _mockUserManager;
        private readonly JwtService _jwtService;

        public JwtServiceTests()
        {
            // Setup configuration mock
            _mockConfiguration = new Mock<IConfiguration>();
            var configurationSection = new Mock<IConfigurationSection>();
            configurationSection.Setup(x => x.Value).Returns("JWTAuthenticationSecuredMangaReaderV3SecretKey");
            _mockConfiguration.Setup(x => x["JWT:Secret"]).Returns("JWTAuthenticationSecuredMangaReaderV3SecretKey");
            _mockConfiguration.Setup(x => x["JWT:ValidIssuer"]).Returns("http://localhost:5000");
            _mockConfiguration.Setup(x => x["JWT:ValidAudience"]).Returns("http://localhost:4200");
            _mockConfiguration.Setup(x => x["JWT:TokenValidityInMinutes"]).Returns("60");
            _mockConfiguration.Setup(x => x["JWT:RefreshTokenValidityInDays"]).Returns("7");

            // Setup UserManager mock
            var userStoreMock = new Mock<IUserStore<User>>();
            _mockUserManager = new Mock<UserManager<User>>(
                userStoreMock.Object, null, null, null, null, null, null, null, null);

            // Create JwtService instance
            _jwtService = new JwtService(_mockConfiguration.Object, _mockUserManager.Object);
        }

        [Fact]
        public void GenerateRefreshToken_ShouldReturnNonEmptyString()
        {
            // Act
            var refreshToken = _jwtService.GenerateRefreshToken();

            // Assert
            refreshToken.Should().NotBeNullOrEmpty();
        }

        [Fact]
        public async Task GenerateJwtToken_ShouldReturnValidToken()
        {
            // Arrange
            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com"
            };

            _mockUserManager.Setup(x => x.GetRolesAsync(It.IsAny<User>()))
                .ReturnsAsync(new List<string> { "User" });

            // Act
            var token = await _jwtService.GenerateJwtToken(user);

            // Assert
            token.Should().NotBeNullOrEmpty();

            // Validate token structure
            var handler = new JwtSecurityTokenHandler();
            var jsonToken = handler.ReadToken(token) as JwtSecurityToken;

            jsonToken.Should().NotBeNull();
            jsonToken!.Claims.Should().Contain(c => c.Type == ClaimTypes.Name && c.Value == "testuser");
            jsonToken.Claims.Should().Contain(c => c.Type == ClaimTypes.Email && c.Value == "test@example.com");
            jsonToken.Claims.Should().Contain(c => c.Type == ClaimTypes.NameIdentifier && c.Value == "user123");
            jsonToken.Claims.Should().Contain(c => c.Type == ClaimTypes.Role && c.Value == "User");
        }

        [Fact]
        public async Task GetPrincipalFromExpiredToken_ShouldReturnPrincipal()
        {
            // Arrange
            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com"
            };

            _mockUserManager.Setup(x => x.GetRolesAsync(It.IsAny<User>()))
                .ReturnsAsync(new List<string> { "User" });

            var token = await _jwtService.GenerateJwtToken(user);

            // Act
            var principal = _jwtService.GetPrincipalFromExpiredToken(token);

            // Assert
            principal.Should().NotBeNull();
            principal!.Identity.Should().NotBeNull();
            principal.Identity!.Name.Should().Be("testuser");
            principal.Claims.Should().Contain(c => c.Type == ClaimTypes.Email && c.Value == "test@example.com");
            principal.Claims.Should().Contain(c => c.Type == ClaimTypes.NameIdentifier && c.Value == "user123");
            principal.Claims.Should().Contain(c => c.Type == ClaimTypes.Role && c.Value == "User");
        }

        [Fact]
        public async Task GenerateTokens_ShouldReturnTokenResponse()
        {
            // Arrange
            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com"
            };

            _mockUserManager.Setup(x => x.GetRolesAsync(It.IsAny<User>()))
                .ReturnsAsync(new List<string> { "User" });

            _mockUserManager.Setup(x => x.UpdateAsync(It.IsAny<User>()))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var tokenResponse = await _jwtService.GenerateTokens(user);

            // Assert
            tokenResponse.Should().NotBeNull();
            tokenResponse.AccessToken.Should().NotBeNullOrEmpty();
            tokenResponse.RefreshToken.Should().NotBeNullOrEmpty();
            tokenResponse.ExpiresAt.Should().BeGreaterThan(0);
            tokenResponse.UserId.Should().Be("user123");
            tokenResponse.Username.Should().Be("testuser");
            tokenResponse.Email.Should().Be("test@example.com");
            tokenResponse.Roles.Should().ContainSingle(r => r == "User");
        }
    }
}