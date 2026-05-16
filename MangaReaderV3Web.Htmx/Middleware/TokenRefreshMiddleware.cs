using MangaReaderV3Web.Generated;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace MangaReaderV3Web.Htmx.Middleware;

/// <summary>
/// Checks the session JWT on every request and transparently refreshes it
/// when expired, so users stay logged in beyond the 60-minute JWT lifetime.
/// </summary>
public class TokenRefreshMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IAuthClient authClient)
    {
        await context.Session.LoadAsync();

        var token = context.Session.GetString("JwtToken");

        // Auth cookie present but session empty (typical after a server/container restart
        // wiping in-memory session while the cookie survives in the browser). Force re-auth
        // so the user isn't trapped: authenticated by cookie but unable to call the API.
        if (token is null && context.User.Identity?.IsAuthenticated == true)
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            await next(context);
            return;
        }

        if (token is not null && IsTokenExpired(token))
        {
            var refreshToken = context.Session.GetString("RefreshToken");
            if (refreshToken is not null)
            {
                try
                {
                    var response = await authClient.RefreshTokenAsync(
                        new TokenRefresh { RefreshToken = refreshToken });
                    context.Session.SetString("JwtToken", response.AccessToken);
                    context.Session.SetString("RefreshToken", response.RefreshToken);
                }
                catch
                {
                    // Refresh failed (token consumed or expired) — force re-login.
                    // Sign out the cookie too so [Authorize] catches them on the next request,
                    // otherwise the auth cookie outlives the JWT and pages silently 401 on API calls.
                    context.Session.Remove("JwtToken");
                    context.Session.Remove("RefreshToken");
                    context.Session.Remove("Username");
                    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                }
            }
            else
            {
                // No refresh token stored — clear the expired token so pages redirect to login
                context.Session.Remove("JwtToken");
                await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        }

        await next(context);
    }

    /// <summary>
    /// Returns true only when the token decodes as a valid JWT with an exp claim
    /// that has already passed. Returns false for malformed tokens (letting the API
    /// reject them with 401 normally) to avoid breaking non-JWT test tokens.
    /// </summary>
    private static bool IsTokenExpired(string token)
    {
        try
        {
            var parts = token.Split('.');
            if (parts.Length != 3) return false; // not a JWT — don't interfere

            var payload = parts[1];
            // Base64url → Base64
            payload = payload.Replace('-', '+').Replace('_', '/');
            payload += (payload.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };

            var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            using var doc = System.Text.Json.JsonDocument.Parse(json);

            // No exp claim → can't determine expiry, let the API decide
            if (!doc.RootElement.TryGetProperty("exp", out var expProp)) return false;

            return DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= expProp.GetInt64();
        }
        catch
        {
            return false; // decode failed — let the API decide via 401
        }
    }
}
