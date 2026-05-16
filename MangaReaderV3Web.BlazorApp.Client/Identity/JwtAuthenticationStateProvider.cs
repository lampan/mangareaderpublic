using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace MangaReaderV3Web.BlazorApp.Client.Identity
{
    public class JwtAuthenticationStateProvider : AuthenticationStateProvider, IAccountManagement
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IJSRuntime _jsRuntime;

        // Cache the auth state to avoid JS interop on every navigation
        private AuthenticationState? _cachedAuthState;
        private string? _cachedToken;

        public JwtAuthenticationStateProvider(IHttpClientFactory httpClientFactory, IJSRuntime jsRuntime)
        {
            _httpClientFactory = httpClientFactory;
            _jsRuntime = jsRuntime;
        }

        public async Task<FormResult> LoginAsync(string email, string password)
        {
            var authClient = _httpClientFactory.CreateClient("Auth");
            var response = await authClient.PostAsJsonAsync("api/Auth/login", new { email, password });

            if (response.IsSuccessStatusCode)
            {
                var tokenResponse = await response.Content.ReadFromJsonAsync<TokenResponse>();
                if (tokenResponse != null)
                {
                    if (OperatingSystem.IsBrowser())
                    {
                        await _jsRuntime.InvokeVoidAsync("localStorage.setItem", "authToken", tokenResponse.AccessToken);
                    }
                }
                ClearCacheAndNotify();
                return new FormResult { Succeeded = true };
            }

            var errorMessage = "Invalid email and/or password.";
            try
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var apiError = JsonSerializer.Deserialize<ApiErrorResponse>(errorContent, options);
                if (apiError != null && !string.IsNullOrEmpty(apiError.Message))
                {
                    errorMessage = apiError.Message;
                }
            }
            catch (JsonException)
            {
                // Use default error message
            }

            return new FormResult
            {
                Succeeded = false,
                ErrorList = new[] { errorMessage }
            };
        }

        public override async Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            if (!OperatingSystem.IsBrowser())
            {
                return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
            }

            // Return cached state if available and token is still valid
            if (_cachedAuthState != null && _cachedToken != null)
            {
                if (!JwtHandler.IsTokenExpired(_cachedToken))
                {
                    return _cachedAuthState;
                }

                // Token expired — clear cache and localStorage
                _cachedAuthState = null;
                _cachedToken = null;
                try
                {
                    await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", "authToken");
                }
                catch (JSException) { }
            }

            var token = await _jsRuntime.InvokeAsync<string>("localStorage.getItem", "authToken");

            if (string.IsNullOrEmpty(token))
            {
                _cachedAuthState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
                _cachedToken = null;
                return _cachedAuthState;
            }

            // Check expiry before creating authenticated state
            if (JwtHandler.IsTokenExpired(token))
            {
                try
                {
                    await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", "authToken");
                }
                catch (JSException) { }
                _cachedAuthState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
                _cachedToken = null;
                return _cachedAuthState;
            }

            try
            {
                var claims = ParseClaimsFromJwt(token);
                var identity = new ClaimsIdentity(claims, "jwt");
                var user = new ClaimsPrincipal(identity);
                _cachedAuthState = new AuthenticationState(user);
                _cachedToken = token;
                return _cachedAuthState;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error parsing JWT: {ex}");
                _cachedAuthState = new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
                _cachedToken = null;
                return _cachedAuthState;
            }
        }

        public async Task LogoutAsync()
        {
            if (OperatingSystem.IsBrowser())
            {
                await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", "authToken");
            }
            ClearCacheAndNotify();
        }

        /// <summary>
        /// Clears the cached auth state and notifies subscribers.
        /// Called by JwtHandler when a token is removed due to expiration or 401.
        /// </summary>
        public void ClearCacheAndNotify()
        {
            _cachedAuthState = null;
            _cachedToken = null;
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        }

        public async Task<FormResult> RegisterAsync(string username, string email, string password)
        {
            // Registration is now admin-only on the API. Use the authenticated MangaApi
            // client so the admin's bearer token is attached via JwtHandler.
            var authClient = _httpClientFactory.CreateClient("MangaApi");
            var response = await authClient.PostAsJsonAsync("api/Auth/register", new { username, email, password, confirmPassword = password });

            if (response.IsSuccessStatusCode)
            {
                return new FormResult { Succeeded = true };
            }

            var errorContent = await response.Content.ReadAsStringAsync();
            var errorList = new[] { "Registration failed." };

            try
            {
                // API returns ApiErrorResponse format: { statusCode, message, errors, traceId }
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var apiError = JsonSerializer.Deserialize<ApiErrorResponse>(errorContent, options);
                if (apiError != null)
                {
                    if (apiError.Errors?.Count > 0)
                    {
                        errorList = apiError.Errors.ToArray();
                    }
                    else if (!string.IsNullOrEmpty(apiError.Message))
                    {
                        errorList = new[] { apiError.Message };
                    }
                }
            }
            catch (JsonException)
            {
                // If parsing fails, use the default error message
            }

            return new FormResult
            {
                Succeeded = false,
                ErrorList = errorList
            };
        }

        // DTO for API error responses
        private class ApiErrorResponse
        {
            public int StatusCode { get; set; }
            public string? Message { get; set; }
            public List<string>? Errors { get; set; }
            public string? TraceId { get; set; }
        }

        public async Task<bool> CheckAuthenticatedAsync()
        {
            if (!OperatingSystem.IsBrowser()) return false;

            var token = await _jsRuntime.InvokeAsync<string>("localStorage.getItem", "authToken");
            if (string.IsNullOrEmpty(token))
            {
                return false;
            }

            var claims = ParseClaimsFromJwt(token);
            var expiration = claims.FirstOrDefault(c => c.Type.Equals("exp"))?.Value;
            if (expiration != null)
            {
                var expirationDate = DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(expiration));
                if (expirationDate <= DateTimeOffset.UtcNow)
                {
                    await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", "authToken");
                    ClearCacheAndNotify();
                    return false;
                }
            }

            return true;
        }

        private IEnumerable<Claim> ParseClaimsFromJwt(string jwt)
        {
            var payload = jwt.Split('.')[1];
            var jsonBytes = ParseBase64WithoutPadding(payload);
            var keyValuePairs = JsonSerializer.Deserialize<Dictionary<string, object>>(jsonBytes);

            var claims = new List<Claim>();
            foreach (var kvp in keyValuePairs)
            {
                if (kvp.Value is JsonElement element && element.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in element.EnumerateArray())
                    {
                        claims.Add(new Claim(kvp.Key, item.GetString() ?? ""));
                    }
                }
                else
                {
                    claims.Add(new Claim(kvp.Key, kvp.Value.ToString()));
                }
            }
            return claims;
        }

        private static byte[] ParseBase64WithoutPadding(string base64)
        {
            switch (base64.Length % 4)
            {
                case 2: base64 += "=="; break;
                case 3: base64 += "="; break;
            }
            return Convert.FromBase64String(base64);
        }

        // Updated class definition to match API response
        public class TokenResponse
        {
            public string AccessToken { get; set; }
            public string RefreshToken { get; set; }
        }
    }
}
