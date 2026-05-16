using System.Security.Claims;
using FluentAssertions;
using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using System.Net;

namespace Test.Controllers
{
    public class AuthControllerTests
    {
        private readonly Mock<UserManager<User>> _mockUserManager;
        private readonly Mock<RoleManager<IdentityRole>> _mockRoleManager;
        private readonly Mock<IJwtService> _mockJwtService;
        private readonly Mock<ILogger<AuthController>> _mockLogger;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _memoryCache;
        private readonly AuthController _controller;

        public AuthControllerTests()
        {
            // Setup UserManager mock
            var userStoreMock = new Mock<IUserStore<User>>();
            _mockUserManager = new Mock<UserManager<User>>(
                userStoreMock.Object, null, null, null, null, null, null, null, null);

            // Setup RoleManager mock
            var roleStoreMock = new Mock<IRoleStore<IdentityRole>>();
            _mockRoleManager = new Mock<RoleManager<IdentityRole>>(
                roleStoreMock.Object, null, null, null, null);

            // Setup JWT service mock
            _mockJwtService = new Mock<IJwtService>();

            // Setup logger mock
            _mockLogger = new Mock<ILogger<AuthController>>();

            _configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Security:AuthRateLimit:login:WindowSeconds"] = "60",
                    ["Security:AuthRateLimit:login:MaxAttempts"] = "100",
                    ["Security:AuthRateLimit:register:WindowSeconds"] = "60",
                    ["Security:AuthRateLimit:register:MaxAttempts"] = "100",
                    ["Security:AllowPublicRegistration"] = "true"
                })
                .Build();
            _memoryCache = new MemoryCache(new MemoryCacheOptions());

            // Create controller instance
            _controller = new AuthController(
                _mockUserManager.Object,
                _mockRoleManager.Object,
                _mockJwtService.Object,
                _mockLogger.Object,
                _configuration,
                _memoryCache);

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    Connection = { RemoteIpAddress = IPAddress.Parse("127.0.0.1") }
                }
            };
        }

        [Fact]
        public async Task Register_WithValidModel_ShouldReturnOk()
        {
            // Arrange
            var model = new Registration
            {
                Email = "test@example.com",
                Username = "testuser",
                Password = "Password123!",
                ConfirmPassword = "Password123!"
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync(It.IsAny<string>()))
                .ReturnsAsync((User?)null);

            _mockUserManager.Setup(x => x.FindByNameAsync(It.IsAny<string>()))
                .ReturnsAsync((User?)null);

            _mockUserManager.Setup(x => x.CreateAsync(It.IsAny<User>(), It.IsAny<string>()))
                .ReturnsAsync(IdentityResult.Success);

            _mockRoleManager.Setup(x => x.RoleExistsAsync(It.IsAny<string>()))
                .ReturnsAsync(true);

            _mockUserManager.Setup(x => x.AddToRoleAsync(It.IsAny<User>(), It.IsAny<string>()))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _controller.Register(model);

            // Assert
            result.Should().BeOfType<OkObjectResult>();
            var okResult = result as OkObjectResult;
            okResult!.Value.Should().Be("User registered successfully");
            _mockUserManager.Verify(
                x => x.CreateAsync(It.Is<User>(u => u.LockoutEnabled), model.Password),
                Times.Once);
        }

        [Fact]
        public async Task Register_WithExistingEmail_ShouldReturnBadRequest()
        {
            // Arrange
            var model = new Registration
            {
                Email = "existing@example.com",
                Username = "testuser",
                Password = "Password123!",
                ConfirmPassword = "Password123!"
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync("existing@example.com"))
                .ReturnsAsync(new User { Email = "existing@example.com" });

            // Act
            var result = await _controller.Register(model);

            // Assert
            result.Should().BeOfType<BadRequestObjectResult>();
            var badRequestResult = result as BadRequestObjectResult;
            badRequestResult!.Value.Should().BeOfType<ApiErrorResponse>();
            var errorResponse = badRequestResult.Value as ApiErrorResponse;
            errorResponse!.Message.Should().Be("Registration failed");
        }

        [Fact]
        public async Task Register_WithExistingUsername_ShouldReturnBadRequest()
        {
            // Arrange
            var model = new Registration
            {
                Email = "new@example.com",
                Username = "existinguser",
                Password = "Password123!",
                ConfirmPassword = "Password123!"
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync("new@example.com"))
                .ReturnsAsync((User?)null);

            _mockUserManager.Setup(x => x.FindByNameAsync("existinguser"))
                .ReturnsAsync(new User { UserName = "existinguser" });

            // Act
            var result = await _controller.Register(model);

            // Assert
            result.Should().BeOfType<BadRequestObjectResult>();
            var badRequestResult = result as BadRequestObjectResult;
            badRequestResult!.Value.Should().BeOfType<ApiErrorResponse>();
            var errorResponse = badRequestResult.Value as ApiErrorResponse;
            errorResponse!.Message.Should().Be("Registration failed");
        }

        [Fact]
        public async Task Login_WithValidCredentials_ShouldReturnToken()
        {
            // Arrange
            var model = new Login
            {
                Email = "test@example.com",
                Password = "Password123!"
            };

            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com"
            };

            var tokenResponse = new TokenResponse
            {
                AccessToken = "access_token",
                RefreshToken = "refresh_token",
                ExpiresAt = 1234567890,
                UserId = "user123",
                Username = "testuser",
                Email = "test@example.com",
                Roles = new List<string> { "User" }
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync("test@example.com"))
                .ReturnsAsync(user);

            _mockUserManager.Setup(x => x.IsLockedOutAsync(user))
                .ReturnsAsync(false);

            _mockUserManager.Setup(x => x.CheckPasswordAsync(user, "Password123!"))
                .ReturnsAsync(true);

            _mockUserManager.Setup(x => x.ResetAccessFailedCountAsync(user))
                .ReturnsAsync(IdentityResult.Success);

            _mockJwtService.Setup(x => x.GenerateTokens(user))
                .ReturnsAsync(tokenResponse);

            // Act
            var result = await _controller.Login(model);

            // Assert
            result.Should().BeOfType<OkObjectResult>();
            var okResult = result as OkObjectResult;
            okResult!.Value.Should().BeEquivalentTo(tokenResponse);
            _mockUserManager.Verify(x => x.ResetAccessFailedCountAsync(user), Times.Once);
        }

        [Fact]
        public async Task Login_WithInvalidCredentials_ShouldReturnUnauthorized()
        {
            // Arrange
            var model = new Login
            {
                Email = "test@example.com",
                Password = "WrongPassword"
            };

            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com"
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync("test@example.com"))
                .ReturnsAsync(user);

            _mockUserManager.Setup(x => x.IsLockedOutAsync(user))
                .ReturnsAsync(false);

            _mockUserManager.Setup(x => x.CheckPasswordAsync(user, "WrongPassword"))
                .ReturnsAsync(false);

            _mockUserManager.Setup(x => x.AccessFailedAsync(user))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _controller.Login(model);

            // Assert
            result.Should().BeOfType<UnauthorizedObjectResult>();
            var unauthorizedResult = result as UnauthorizedObjectResult;
            unauthorizedResult!.Value.Should().BeOfType<ApiErrorResponse>();
            var errorResponse = unauthorizedResult.Value as ApiErrorResponse;
            errorResponse!.Message.Should().Be("Invalid email or password");
            _mockUserManager.Verify(x => x.AccessFailedAsync(user), Times.Once);
        }

        [Fact]
        public async Task Login_WithLockedOutUser_ShouldReturnUnauthorized()
        {
            // Arrange
            var model = new Login
            {
                Email = "locked@example.com",
                Password = "Password123!"
            };

            var user = new User
            {
                Id = "user-locked",
                UserName = "lockeduser",
                Email = "locked@example.com"
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync("locked@example.com"))
                .ReturnsAsync(user);

            _mockUserManager.Setup(x => x.IsLockedOutAsync(user))
                .ReturnsAsync(true);

            // Act
            var result = await _controller.Login(model);

            // Assert
            result.Should().BeOfType<UnauthorizedObjectResult>();
            var unauthorizedResult = result as UnauthorizedObjectResult;
            unauthorizedResult!.Value.Should().BeOfType<ApiErrorResponse>();
            var errorResponse = unauthorizedResult.Value as ApiErrorResponse;
            errorResponse!.Message.Should().Be("Invalid email or password");
            _mockUserManager.Verify(x => x.CheckPasswordAsync(It.IsAny<User>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task Login_WithSoftDeletedUser_ShouldReturnUnauthorized()
        {
            // Arrange
            var model = new Login
            {
                Email = "deleted@example.com",
                Password = "Password123!"
            };

            var user = new User
            {
                Id = "user-deleted",
                UserName = "deleteduser",
                Email = "deleted@example.com",
                IsDeleted = true
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync("deleted@example.com"))
                .ReturnsAsync(user);

            // Act
            var result = await _controller.Login(model);

            // Assert
            result.Should().BeOfType<UnauthorizedObjectResult>();
            var unauthorizedResult = result as UnauthorizedObjectResult;
            unauthorizedResult!.Value.Should().BeOfType<ApiErrorResponse>();
            var errorResponse = unauthorizedResult.Value as ApiErrorResponse;
            errorResponse!.Message.Should().Be("Invalid email or password");
            _mockUserManager.Verify(x => x.CheckPasswordAsync(It.IsAny<User>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task RefreshToken_WithValidTokens_ShouldReturnNewTokens()
        {
            // Arrange
            var model = new TokenRefresh
            {
                AccessToken = "expired_token",
                RefreshToken = "valid_refresh_token"
            };

            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com",
                RefreshToken = "valid_refresh_token",
                RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(1)
            };

            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "user123")
            }));

            var tokenResponse = new TokenResponse
            {
                AccessToken = "new_access_token",
                RefreshToken = "new_refresh_token",
                ExpiresAt = 1234567890,
                UserId = "user123",
                Username = "testuser",
                Email = "test@example.com",
                Roles = new List<string> { "User" }
            };

            _mockJwtService.Setup(x => x.GetPrincipalFromExpiredToken("expired_token"))
                .Returns(principal);

            _mockUserManager.Setup(x => x.FindByIdAsync("user123"))
                .ReturnsAsync(user);

            _mockUserManager.Setup(x => x.UpdateAsync(It.IsAny<User>()))
                .ReturnsAsync(IdentityResult.Success);

            _mockJwtService.Setup(x => x.GenerateTokens(user))
                .ReturnsAsync(tokenResponse);

            // Act
            var result = await _controller.RefreshToken(model);

            // Assert
            result.Should().BeOfType<OkObjectResult>();
            var okResult = result as OkObjectResult;
            okResult!.Value.Should().BeEquivalentTo(tokenResponse);
        }

        [Fact]
        public async Task RefreshToken_WithReusedRefreshToken_ShouldReturnUnauthorizedOnSecondAttempt()
        {
            // Arrange
            var model = new TokenRefresh
            {
                AccessToken = "expired_token",
                RefreshToken = "valid_refresh_token"
            };

            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com",
                RefreshToken = "valid_refresh_token",
                RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(1)
            };

            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "user123")
            }));

            var tokenResponse = new TokenResponse
            {
                AccessToken = "new_access_token",
                RefreshToken = "new_refresh_token",
                ExpiresAt = 1234567890,
                UserId = "user123",
                Username = "testuser",
                Email = "test@example.com",
                Roles = new List<string> { "User" }
            };

            _mockJwtService.Setup(x => x.GetPrincipalFromExpiredToken("expired_token"))
                .Returns(principal);

            _mockUserManager.Setup(x => x.FindByIdAsync("user123"))
                .ReturnsAsync(user);

            _mockUserManager.Setup(x => x.UpdateAsync(It.IsAny<User>()))
                .ReturnsAsync(IdentityResult.Success);

            _mockJwtService.Setup(x => x.GenerateTokens(user))
                .ReturnsAsync(tokenResponse);

            // Act
            var first = await _controller.RefreshToken(model);
            var second = await _controller.RefreshToken(model);

            // Assert
            first.Should().BeOfType<OkObjectResult>();
            second.Should().BeOfType<UnauthorizedObjectResult>();
        }

        [Fact]
        public async Task RefreshToken_WithInvalidRefreshToken_ShouldReturnUnauthorized()
        {
            // Arrange
            var model = new TokenRefresh
            {
                AccessToken = "expired_token",
                RefreshToken = "invalid_refresh_token"
            };

            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com",
                RefreshToken = "valid_refresh_token",
                RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(1)
            };

            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "user123")
            }));

            _mockJwtService.Setup(x => x.GetPrincipalFromExpiredToken("expired_token"))
                .Returns(principal);

            _mockUserManager.Setup(x => x.FindByIdAsync("user123"))
                .ReturnsAsync(user);

            // Act
            var result = await _controller.RefreshToken(model);

            // Assert
            result.Should().BeOfType<UnauthorizedObjectResult>();
            var unauthorizedResult = result as UnauthorizedObjectResult;
            unauthorizedResult!.Value.Should().BeOfType<ApiErrorResponse>();
            var errorResponse = unauthorizedResult.Value as ApiErrorResponse;
            errorResponse!.Message.Should().Be("Invalid refresh token or token expired");
        }

        [Fact]
        public async Task RefreshToken_WithSoftDeletedUser_ShouldReturnUnauthorized()
        {
            // Arrange
            var model = new TokenRefresh
            {
                AccessToken = "expired_token",
                RefreshToken = "valid_refresh_token"
            };

            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com",
                RefreshToken = "valid_refresh_token",
                RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(1),
                IsDeleted = true
            };

            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "user123")
            }));

            _mockJwtService.Setup(x => x.GetPrincipalFromExpiredToken("expired_token"))
                .Returns(principal);

            _mockUserManager.Setup(x => x.FindByIdAsync("user123"))
                .ReturnsAsync(user);

            // Act
            var result = await _controller.RefreshToken(model);

            // Assert
            result.Should().BeOfType<UnauthorizedObjectResult>();
            var unauthorizedResult = result as UnauthorizedObjectResult;
            unauthorizedResult!.Value.Should().BeOfType<ApiErrorResponse>();
            var errorResponse = unauthorizedResult.Value as ApiErrorResponse;
            errorResponse!.Message.Should().Be("Invalid refresh token or token expired");
        }

        [Fact]
        public async Task Revoke_WithAuthenticatedUser_ShouldRevokeToken()
        {
            // Arrange
            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com",
                RefreshToken = "refresh_token"
            };

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, "user123")
            };
            var identity = new ClaimsIdentity(claims, "Test");
            var claimsPrincipal = new ClaimsPrincipal(identity);

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = claimsPrincipal
                }
            };

            _mockUserManager.Setup(x => x.FindByIdAsync("user123"))
                .ReturnsAsync(user);

            _mockUserManager.Setup(x => x.UpdateAsync(It.Is<User>(u => u.RefreshToken == null)))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _controller.Revoke();

            // Assert
            result.Should().BeOfType<OkObjectResult>();
            var okResult = result as OkObjectResult;
            okResult!.Value.Should().Be("Token revoked successfully");
        }

        [Fact]
        public async Task GetCurrentUser_WithAuthenticatedUser_ShouldReturnUserInfo()
        {
            // Arrange
            var user = new User
            {
                Id = "user123",
                UserName = "testuser",
                Email = "test@example.com"
            };

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, "user123")
            };
            var identity = new ClaimsIdentity(claims, "Test");
            var claimsPrincipal = new ClaimsPrincipal(identity);

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = claimsPrincipal
                }
            };

            _mockUserManager.Setup(x => x.FindByIdAsync("user123"))
                .ReturnsAsync(user);

            _mockUserManager.Setup(x => x.GetRolesAsync(user))
                .ReturnsAsync(new List<string> { "User" });

            // Act
            var result = await _controller.GetCurrentUser();

            // Assert
            result.Should().BeOfType<OkObjectResult>();
            var okResult = result as OkObjectResult;
            okResult!.Value.Should().BeOfType<UserDTO>();
            var userDto = okResult.Value as UserDTO;
            userDto!.Id.Should().Be("user123");
            userDto.Username.Should().Be("testuser");
            userDto.Email.Should().Be("test@example.com");
            userDto.Roles.Should().ContainSingle(r => r == "User");
        }

        [Fact]
        public async Task Login_WhenRateLimitExceeded_ShouldReturnTooManyRequests()
        {
            // Arrange
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Security:AuthRateLimit:login:WindowSeconds"] = "60",
                    ["Security:AuthRateLimit:login:MaxAttempts"] = "1",
                    ["Security:AllowPublicRegistration"] = "true"
                })
                .Build();

            var controller = new AuthController(
                _mockUserManager.Object,
                _mockRoleManager.Object,
                _mockJwtService.Object,
                _mockLogger.Object,
                config,
                new MemoryCache(new MemoryCacheOptions()));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    Connection = { RemoteIpAddress = IPAddress.Parse("127.0.0.1") }
                }
            };

            var model = new Login { Email = "test@example.com", Password = "Password123!" };
            var user = new User { Id = "user123", UserName = "testuser", Email = "test@example.com" };
            var tokenResponse = new TokenResponse { AccessToken = "t", RefreshToken = "r", UserId = "user123", Username = "testuser", Email = "test@example.com", Roles = new List<string>() };

            _mockUserManager.Setup(x => x.FindByEmailAsync("test@example.com")).ReturnsAsync(user);
            _mockUserManager.Setup(x => x.IsLockedOutAsync(user)).ReturnsAsync(false);
            _mockUserManager.Setup(x => x.CheckPasswordAsync(user, "Password123!")).ReturnsAsync(true);
            _mockUserManager.Setup(x => x.ResetAccessFailedCountAsync(user)).ReturnsAsync(IdentityResult.Success);
            _mockJwtService.Setup(x => x.GenerateTokens(user)).ReturnsAsync(tokenResponse);

            // Act
            var first = await controller.Login(model);
            var second = await controller.Login(model);

            // Assert
            first.Should().BeOfType<OkObjectResult>();
            second.Should().BeOfType<ObjectResult>();
            var secondResult = second as ObjectResult;
            secondResult!.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
            controller.Response.Headers.ContainsKey("Retry-After").Should().BeTrue();
        }

        [Fact]
        public async Task Register_WhenRateLimitExceeded_ShouldReturnTooManyRequests()
        {
            // Arrange
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Security:AuthRateLimit:register:WindowSeconds"] = "60",
                    ["Security:AuthRateLimit:register:MaxAttempts"] = "1",
                    ["Security:AllowPublicRegistration"] = "true"
                })
                .Build();

            var controller = new AuthController(
                _mockUserManager.Object,
                _mockRoleManager.Object,
                _mockJwtService.Object,
                _mockLogger.Object,
                config,
                new MemoryCache(new MemoryCacheOptions()));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    Connection = { RemoteIpAddress = IPAddress.Parse("127.0.0.1") }
                }
            };

            var model = new Registration
            {
                Email = "new@example.com",
                Username = "newuser",
                Password = "Password123!",
                ConfirmPassword = "Password123!"
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync(It.IsAny<string>())).ReturnsAsync((User?)null);
            _mockUserManager.Setup(x => x.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((User?)null);
            _mockUserManager.Setup(x => x.CreateAsync(It.IsAny<User>(), It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);
            _mockRoleManager.Setup(x => x.RoleExistsAsync(It.IsAny<string>())).ReturnsAsync(true);
            _mockUserManager.Setup(x => x.AddToRoleAsync(It.IsAny<User>(), It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);

            // Act
            var first = await controller.Register(model);
            var second = await controller.Register(model);

            // Assert
            first.Should().BeOfType<OkObjectResult>();
            second.Should().BeOfType<ObjectResult>();
            var secondResult = second as ObjectResult;
            secondResult!.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
            controller.Response.Headers.ContainsKey("Retry-After").Should().BeTrue();
        }

        [Fact]
        public async Task Login_WhenRateLimitDisabled_ShouldNotReturnTooManyRequests()
        {
            // Arrange
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Security:AuthRateLimit:Enabled"] = "false",
                    ["Security:AuthRateLimit:login:WindowSeconds"] = "60",
                    ["Security:AuthRateLimit:login:MaxAttempts"] = "1"
                })
                .Build();

            var controller = new AuthController(
                _mockUserManager.Object,
                _mockRoleManager.Object,
                _mockJwtService.Object,
                _mockLogger.Object,
                config,
                new MemoryCache(new MemoryCacheOptions()));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    Connection = { RemoteIpAddress = IPAddress.Parse("127.0.0.1") }
                }
            };

            var model = new Login { Email = "test@example.com", Password = "Password123!" };
            var user = new User { Id = "user123", UserName = "testuser", Email = "test@example.com" };
            var tokenResponse = new TokenResponse
            {
                AccessToken = "t",
                RefreshToken = "r",
                UserId = "user123",
                Username = "testuser",
                Email = "test@example.com",
                Roles = new List<string>()
            };

            _mockUserManager.Setup(x => x.FindByEmailAsync("test@example.com")).ReturnsAsync(user);
            _mockUserManager.Setup(x => x.IsLockedOutAsync(user)).ReturnsAsync(false);
            _mockUserManager.Setup(x => x.CheckPasswordAsync(user, "Password123!")).ReturnsAsync(true);
            _mockUserManager.Setup(x => x.ResetAccessFailedCountAsync(user)).ReturnsAsync(IdentityResult.Success);
            _mockJwtService.Setup(x => x.GenerateTokens(user)).ReturnsAsync(tokenResponse);

            // Act
            var first = await controller.Login(model);
            var second = await controller.Login(model);

            // Assert
            first.Should().BeOfType<OkObjectResult>();
            second.Should().BeOfType<OkObjectResult>();
        }
    }
}
