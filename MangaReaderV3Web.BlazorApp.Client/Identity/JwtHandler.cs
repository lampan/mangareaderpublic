using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using System.IdentityModel.Tokens.Jwt;

namespace MangaReaderV3Web.BlazorApp.Client.Identity
{
    public class JwtHandler : DelegatingHandler
    {
        private readonly IJSRuntime _jsRuntime;
        private readonly NavigationManager _navigationManager;
        private readonly JwtAuthenticationStateProvider _authStateProvider;

        public JwtHandler(IJSRuntime jsRuntime, NavigationManager navigationManager, JwtAuthenticationStateProvider authStateProvider)
        {
            _jsRuntime = jsRuntime;
            _navigationManager = navigationManager;
            _authStateProvider = authStateProvider;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!OperatingSystem.IsBrowser())
            {
                // During server pre-render, just pass through without auth
                return await base.SendAsync(request, cancellationToken);
            }

            string? token = null;
            try
            {
                token = await _jsRuntime.InvokeAsync<string>("localStorage.getItem", "authToken");
            }
            catch (JSException)
            {
                // localStorage unavailable (e.g., during prerendering)
            }

            if (!string.IsNullOrEmpty(token))
            {
                if (IsTokenExpired(token))
                {
                    // Token expired, clear it and notify auth state
                    try
                    {
                        await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", "authToken");
                    }
                    catch (JSException) { }
                    _authStateProvider.ClearCacheAndNotify();
                    _navigationManager.NavigateTo("login");
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                }

                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            var response = await base.SendAsync(request, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Verify if we were authorized to begin with
                if (!string.IsNullOrEmpty(token))
                {
                    try
                    {
                        await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", "authToken");
                    }
                    catch (JSException) { }
                    _authStateProvider.ClearCacheAndNotify();
                    _navigationManager.NavigateTo("login");
                }
            }

            return response;
        }

        public static bool IsTokenExpired(string token)
        {
            try
            {
                var handler = new JwtSecurityTokenHandler();
                var jwtToken = handler.ReadJwtToken(token);
                return jwtToken.ValidTo < DateTime.UtcNow;
            }
            catch (Exception)
            {
                // Malformed token — treat as expired
                return true;
            }
        }
    }
}
