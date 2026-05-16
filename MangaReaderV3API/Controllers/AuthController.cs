using System.Security.Claims;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Extensions;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using System.Collections.Concurrent;
using System.Threading;

namespace MangaReaderAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly UserManager<User> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IJwtService _jwtService;
        private readonly ILogger<AuthController> _logger;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _memoryCache;
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> RefreshTokenLocks = new();
        // Fixed 32-slot striped lock array: prevents unbounded growth under IP churn (replaces per-IP dict)
        private static readonly object[] RateLimitStripedLocks =
            Enumerable.Range(0, 32).Select(_ => new object()).ToArray();

        public AuthController(
            UserManager<User> userManager,
            RoleManager<IdentityRole> roleManager,
            IJwtService jwtService,
            ILogger<AuthController> logger,
            IConfiguration configuration,
            IMemoryCache memoryCache)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _jwtService = jwtService;
            _logger = logger;
            _configuration = configuration;
            _memoryCache = memoryCache;
        }

        /// <summary>
        /// Registers a new user
        /// </summary>
        /// <param name="model">The registration information</param>
        /// <returns>The result of the registration</returns>
        /// <response code="200">Returns success message if registration is successful</response>
        /// <response code="400">If the registration information is invalid</response>
        [HttpPost]
        [Route("register")]
        [ProducesResponseType(typeof(string), 200)]
        [ProducesResponseType(typeof(IEnumerable<string>), 400)]
        [ProducesResponseType(403)]
        public async Task<IActionResult> Register([FromBody] Registration model)
        {
            // Public registration is gated by Security:AllowPublicRegistration (default false).
            // When disabled, only authenticated admins can mint accounts via this endpoint;
            // admins can also use POST /api/admin/users for the same effect with role assignment.
            var allowPublic = _configuration.GetValue("Security:AllowPublicRegistration", false);
            if (!allowPublic && !User.IsInRole("Admin"))
            {
                return this.ApiError(StatusCodes.Status403Forbidden, "Registration is disabled. Contact an administrator to create an account.");
            }

            if (IsRateLimited("register", out var registerRetryAfterSeconds))
            {
                Response.Headers["Retry-After"] = registerRetryAfterSeconds.ToString();
                return this.ApiError(StatusCodes.Status429TooManyRequests, "Too many registration attempts. Please try again later.");
            }

            if (!ModelState.IsValid)
            {
                return this.ApiBadRequest("Validation failed", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            }

            // Use a single generic failure message to avoid account enumeration.
            var userExists = await _userManager.FindByEmailAsync(model.Email);
            var userWithUsername = await _userManager.FindByNameAsync(model.Username);
            if (userExists != null || userWithUsername != null)
            {
                return this.ApiBadRequest("Registration failed");
            }

            // Create the user
            var user = new User
            {
                Email = model.Email,
                SecurityStamp = Guid.NewGuid().ToString(),
                UserName = model.Username,
                LockoutEnabled = true
            };

            var result = await _userManager.CreateAsync(user, model.Password);
            if (!result.Succeeded)
            {
                return this.ApiBadRequest("Registration failed", result.Errors.Select(e => e.Description));
            }

            // Add user to User role
            if (!await _roleManager.RoleExistsAsync("User"))
            {
                await _roleManager.CreateAsync(new IdentityRole("User"));
            }

            await _userManager.AddToRoleAsync(user, "User");

            return Ok("User registered successfully");
        }

        /// <summary>
        /// Authenticates a user and returns a JWT token
        /// </summary>
        /// <param name="model">The login information</param>
        /// <returns>The JWT token</returns>
        /// <response code="200">Returns the JWT token if authentication is successful</response>
        /// <response code="401">If the authentication fails</response>
        [HttpPost]
        [Route("login")]
        [ProducesResponseType(typeof(TokenResponse), 200)]
        [ProducesResponseType(401)]
        public async Task<IActionResult> Login([FromBody] Login model)
        {
            if (IsRateLimited("login", out var loginRetryAfterSeconds))
            {
                Response.Headers["Retry-After"] = loginRetryAfterSeconds.ToString();
                return this.ApiError(StatusCodes.Status429TooManyRequests, "Too many login attempts. Please try again later.");
            }

            if (!ModelState.IsValid)
            {
                return this.ApiBadRequest("Validation failed", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            }

            // Find user by email
            var user = await _userManager.FindByEmailAsync(model.Email);
            if (user == null)
            {
                return this.ApiUnauthorized("Invalid email or password");
            }

            // Block authentication for soft-deleted users.
            if (user.IsDeleted)
            {
                _logger.LogWarning("Login attempt for soft-deleted user {UserId}", user.Id);
                return this.ApiUnauthorized("Invalid email or password");
            }

            // Respect account lockout policy before password validation.
            if (await _userManager.IsLockedOutAsync(user))
            {
                return this.ApiUnauthorized("Invalid email or password");
            }

            // Check password
            var isPasswordValid = await _userManager.CheckPasswordAsync(user, model.Password);
            if (!isPasswordValid)
            {
                await _userManager.AccessFailedAsync(user);
                return this.ApiUnauthorized("Invalid email or password");
            }

            await _userManager.ResetAccessFailedCountAsync(user);

            // Generate tokens
            var tokenResponse = await _jwtService.GenerateTokens(user);
            return Ok(tokenResponse);
        }

        private bool IsRateLimited(string actionName, out int retryAfterSeconds)
        {
            var rateLimitEnabled = _configuration.GetValue("Security:AuthRateLimit:Enabled", true);
            if (!rateLimitEnabled)
            {
                retryAfterSeconds = 0;
                return false;
            }

            var remoteIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var key = $"auth-rate:{actionName}:{remoteIp}";

            var windowSeconds = Math.Clamp(
                _configuration.GetValue($"Security:AuthRateLimit:{actionName}:WindowSeconds", 60),
                1,
                3600);

            var maxAttempts = Math.Clamp(
                _configuration.GetValue($"Security:AuthRateLimit:{actionName}:MaxAttempts", 10),
                1,
                500);

            var now = DateTimeOffset.UtcNow;
            var window = TimeSpan.FromSeconds(windowSeconds);
            var lockObject = RateLimitStripedLocks[Math.Abs(key.GetHashCode()) % RateLimitStripedLocks.Length];

            lock (lockObject)
            {
                if (!_memoryCache.TryGetValue<AuthRateLimitState>(key, out var state) ||
                    state == null ||
                    state.WindowStart + window <= now)
                {
                    state = new AuthRateLimitState
                    {
                        WindowStart = now,
                        AttemptCount = 0
                    };
                }

                var attemptNumber = Interlocked.Increment(ref state.AttemptCount);
                _memoryCache.Set(key, state, state.WindowStart + window);

                if (attemptNumber > maxAttempts)
                {
                    retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((state.WindowStart + window - now).TotalSeconds));
                    return true;
                }
            }

            retryAfterSeconds = 0;
            return false;
        }

        private sealed class AuthRateLimitState
        {
            public DateTimeOffset WindowStart { get; set; }
            public int AttemptCount;
        }

        /// <summary>
        /// Refreshes an expired JWT token
        /// </summary>
        /// <param name="model">The token refresh information</param>
        /// <returns>The new JWT token</returns>
        /// <response code="200">Returns the new JWT token if refresh is successful</response>
        /// <response code="401">If the refresh token is invalid or expired</response>
        [HttpPost]
        [Route("refresh-token")]
        [ProducesResponseType(typeof(TokenResponse), 200)]
        [ProducesResponseType(401)]
        public async Task<IActionResult> RefreshToken([FromBody] TokenRefresh model)
        {
            if (!ModelState.IsValid)
            {
                return this.ApiBadRequest("Validation failed", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            }

            // Get principal from expired token
            var principal = _jwtService.GetPrincipalFromExpiredToken(model.AccessToken);
            if (principal == null)
            {
                return this.ApiUnauthorized("Invalid access token");
            }

            // Get user ID from claims
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return this.ApiUnauthorized("Invalid access token");
            }

            var refreshLock = RefreshTokenLocks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
            await refreshLock.WaitAsync();
            try
            {
                // Re-read user inside lock to ensure one-time refresh token semantics.
                var user = await _userManager.FindByIdAsync(userId);
                if (user == null || user.IsDeleted || user.RefreshToken != model.RefreshToken || user.RefreshTokenExpiryTime <= DateTime.UtcNow)
                {
                    return this.ApiUnauthorized("Invalid refresh token or token expired");
                }

                // Consume current refresh token before issuing a replacement.
                user.RefreshToken = null;
                user.RefreshTokenExpiryTime = DateTime.UtcNow;
                var consumeResult = await _userManager.UpdateAsync(user);
                if (!consumeResult.Succeeded)
                {
                    _logger.LogWarning("Failed to consume refresh token for user {UserId}", user.Id);
                    return this.ApiUnauthorized("Invalid refresh token or token expired");
                }

                var tokenResponse = await _jwtService.GenerateTokens(user);
                return Ok(tokenResponse);
            }
            finally
            {
                refreshLock.Release();
                // Remove when idle; TryRemove(KeyValuePair) only removes our exact instance, not a newer one
                if (refreshLock.CurrentCount == 1)
                    RefreshTokenLocks.TryRemove(new KeyValuePair<string, SemaphoreSlim>(userId, refreshLock));
            }
        }

        /// <summary>
        /// Revokes the refresh token for the current user
        /// </summary>
        /// <returns>Success message</returns>
        /// <response code="200">Returns success message if revocation is successful</response>
        /// <response code="401">If the user is not authenticated</response>
        [HttpPost]
        [Route("revoke")]
        [Authorize]
        [ProducesResponseType(typeof(string), 200)]
        [ProducesResponseType(401)]
        public async Task<IActionResult> Revoke()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return this.ApiUnauthorized("User not authenticated");
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return this.ApiUnauthorized("User not found");
            }

            // Revoke refresh token
            user.RefreshToken = null;
            await _userManager.UpdateAsync(user);

            return Ok("Token revoked successfully");
        }

        /// <summary>
        /// Gets the current user's information
        /// </summary>
        /// <returns>The user information</returns>
        /// <response code="200">Returns the user information</response>
        /// <response code="401">If the user is not authenticated</response>
        [HttpGet]
        [Route("me")]
        [Authorize]
        [ProducesResponseType(typeof(UserDTO), 200)]
        [ProducesResponseType(401)]
        public async Task<IActionResult> GetCurrentUser()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return this.ApiUnauthorized("User not authenticated");
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return this.ApiUnauthorized("User not found");
            }

            var roles = await _userManager.GetRolesAsync(user);

            var userDto = new UserDTO
            {
                Id = user.Id,
                Email = user.Email ?? string.Empty,
                Username = user.UserName ?? string.Empty,
                Roles = roles.ToList()
            };

            return Ok(userDto);
        }
    }
}
