using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace Test.Helpers
{
    /// <summary>
    /// Helper class for authentication-related test operations
    /// </summary>
    public class AuthTestHelper
    {
        private readonly HttpClient _client;
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        /// <summary>
        /// Creates a new instance of AuthTestHelper
        /// </summary>
        /// <param name="client">The HTTP client to use for requests</param>
        public AuthTestHelper(HttpClient client)
        {
            _client = client;
        }

        /// <summary>
        /// Registers a new user with a unique email and username
        /// </summary>
        /// <returns>The registration model used</returns>
        public async Task<Registration> RegisterNewUserAsync()
        {
            var uniqueId = Guid.NewGuid().ToString("N");
            var registerModel = new Registration
            {
                Email = $"test.{uniqueId}@example.com",
                Username = $"testuser_{uniqueId}",
                Password = "Password123!",
                ConfirmPassword = "Password123!"
            };

            var response = await _client.PostAsJsonAsync("/api/Auth/register", registerModel);
            response.EnsureSuccessStatusCode();

            return registerModel;
        }

        /// <summary>
        /// Logs in a user and returns the token response
        /// </summary>
        /// <param name="email">The user's email</param>
        /// <param name="password">The user's password</param>
        /// <returns>The token response</returns>
        public async Task<TokenResponse> LoginAsync(string email, string password)
        {
            var loginModel = new Login
            {
                Email = email,
                Password = password
            };

            var response = await _client.PostAsJsonAsync("/api/Auth/login", loginModel);
            response.EnsureSuccessStatusCode();

            var tokenResponse = await response.Content.ReadFromJsonAsync<TokenResponse>(_jsonOptions);
            return tokenResponse!;
        }

        /// <summary>
        /// Registers a new user and logs in, returning the token response
        /// </summary>
        /// <returns>The token response</returns>
        public async Task<(Registration User, TokenResponse Tokens)> RegisterAndLoginAsync()
        {
            var user = await RegisterNewUserAsync();
            var tokens = await LoginAsync(user.Email, user.Password);
            return (user, tokens);
        }

        /// <summary>
        /// Sets the authorization header with a bearer token
        /// </summary>
        /// <param name="token">The access token</param>
        public void SetAuthToken(string token)
        {
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        /// <summary>
        /// Clears the authorization header
        /// </summary>
        public void ClearAuthToken()
        {
            _client.DefaultRequestHeaders.Authorization = null;
        }

        /// <summary>
        /// Refreshes an access token
        /// </summary>
        /// <param name="accessToken">The current access token</param>
        /// <param name="refreshToken">The refresh token</param>
        /// <returns>The new token response</returns>
        public async Task<TokenResponse> RefreshTokenAsync(string accessToken, string refreshToken)
        {
            var refreshModel = new TokenRefresh
            {
                AccessToken = accessToken,
                RefreshToken = refreshToken
            };

            var response = await _client.PostAsJsonAsync("/api/Auth/refresh-token", refreshModel);
            response.EnsureSuccessStatusCode();

            var tokenResponse = await response.Content.ReadFromJsonAsync<TokenResponse>(_jsonOptions);
            return tokenResponse!;
        }

        /// <summary>
        /// Revokes the current user's refresh token
        /// </summary>
        public async Task RevokeTokenAsync()
        {
            var response = await _client.PostAsync("/api/Auth/revoke", null);
            response.EnsureSuccessStatusCode();
        }

        /// <summary>
        /// Gets the current user's information
        /// </summary>
        /// <returns>The user DTO</returns>
        public async Task<UserDTO> GetCurrentUserAsync()
        {
            var response = await _client.GetAsync("/api/Auth/me");
            response.EnsureSuccessStatusCode();

            var userDto = await response.Content.ReadFromJsonAsync<UserDTO>(_jsonOptions);
            return userDto!;
        }
    }
}