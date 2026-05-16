using System.Security.Claims;
using System.Text.Json;
using MangaReaderV3Web.Htmx.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MangaReaderV3Web.Htmx.Pages;

[AllowAnonymous]
public class LoginModel(AuthApiClient authApi) : PageModel
{
    [BindProperty]
    public string Username { get; set; } = string.Empty;

    [BindProperty]
    public string Password { get; set; } = string.Empty;

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public string? ErrorMessage { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        var result = await authApi.LoginAsync(Username, Password);
        if (!result.Success)
        {
            ErrorMessage = result.Error;
            return Page();
        }

        HttpContext.Session.SetString("JwtToken", result.Token!);
        HttpContext.Session.SetString("RefreshToken", result.RefreshToken!);
        HttpContext.Session.SetString("Username", Username);

        var principal = BuildPrincipal(Username, result.Token!);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl))
        {
            return LocalRedirect(ReturnUrl);
        }
        return RedirectToPage("/Manga/Index");
    }

    private static ClaimsPrincipal BuildPrincipal(string username, string jwt)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, username)
        };

        // Pull email + roles from the JWT payload so [Authorize(Roles="Admin")]
        // works without a separate "who am I" round-trip.
        foreach (var c in ReadJwtClaims(jwt))
        {
            claims.Add(c);
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme,
            nameType: ClaimTypes.Name, roleType: ClaimTypes.Role);
        return new ClaimsPrincipal(identity);
    }

    private static IEnumerable<Claim> ReadJwtClaims(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3) yield break;

        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload += (payload.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };

        Dictionary<string, JsonElement>? map;
        try
        {
            var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            map = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
        }
        catch
        {
            yield break;
        }
        if (map is null) yield break;

        if (map.TryGetValue("email", out var email) && email.ValueKind == JsonValueKind.String)
        {
            yield return new Claim(ClaimTypes.Email, email.GetString()!);
        }

        // ASP.NET Core Identity-issued JWTs use the "role" short name.
        if (map.TryGetValue("role", out var role))
        {
            if (role.ValueKind == JsonValueKind.String)
            {
                yield return new Claim(ClaimTypes.Role, role.GetString()!);
            }
            else if (role.ValueKind == JsonValueKind.Array)
            {
                foreach (var r in role.EnumerateArray())
                {
                    if (r.ValueKind == JsonValueKind.String)
                        yield return new Claim(ClaimTypes.Role, r.GetString()!);
                }
            }
        }
    }
}
