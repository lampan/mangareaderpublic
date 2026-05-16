using MangaReaderV3Web.Htmx.Services;
using MangaReaderV3Web.Generated;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.FileProviders;
using System.IO;
using System.IO.Compression;

var builder = WebApplication.CreateBuilder(args);
var pathBase = builder.Configuration["PathBase"];
var cookiePath = string.IsNullOrWhiteSpace(pathBase) ? "/" : pathBase;

builder.Services.AddRazorPages();
builder.Services.AddHttpContextAccessor();

// Response compression: shrinks HTMX HTML partials and any text payloads we serve
// directly from this process. Static files compressed at the nginx layer in prod;
// this covers dev runs and the partials nginx sees as text/html.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[]
    {
        "text/html; charset=utf-8",
        "application/json; charset=utf-8"
    });
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

var dataProtectionPath = builder.Configuration["DataProtection:KeyPath"] ?? "/app/.keys";
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath));

// Session for storing JWT tokens (cookie-based auth)
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(2);
    options.Cookie.Name = "MangaReaderV3.Htmx.Session";
    options.Cookie.Path = cookiePath;
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "MangaReaderV3.Htmx.Antiforgery";
    options.Cookie.Path = cookiePath;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

// Cookie auth runs alongside the existing session: the auth cookie carries the
// ClaimsPrincipal (so [Authorize] / fallback policy works); the session still
// holds the JWT for outbound API calls. Login.cshtml.cs writes both at sign-in.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "MangaReaderV3.Htmx.Auth";
        options.Cookie.Path = cookiePath;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.LoginPath = "/Login";
        options.LogoutPath = "/Logout";
        options.ReturnUrlParameter = "returnUrl";
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
        options.SlidingExpiration = true;

        // HTMX swallows 302s during partial swaps. Emit HX-Redirect on auth-triggered
        // redirects so the browser performs a real navigation to the login page.
        options.Events.OnRedirectToLogin = ctx =>
        {
            if (ctx.Request.Headers.ContainsKey("HX-Request"))
            {
                ctx.Response.Headers["HX-Redirect"] = ctx.RedirectUri;
                ctx.Response.StatusCode = StatusCodes.Status200OK;
            }
            else
            {
                ctx.Response.Redirect(ctx.RedirectUri);
            }
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization(options =>
{
    if (builder.Configuration.GetValue("Security:RequireAuthentication", true))
    {
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();
    }
    // When off: only pages with explicit [Authorize] attributes gate.
});

// API HttpClient
var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "http://localhost:5002";

builder.Services.AddHttpClient("MangaApi", client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.DefaultRequestHeaders.Accept.Add(
        new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));
});

builder.Services.AddScoped<IAuthClient>(sp =>
{
    var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient("MangaApi");
    var client = new AuthClient(httpClient) { HttpClient = httpClient };
    client.BaseUrl = apiBaseUrl;
    return client;
});
builder.Services.AddScoped<IMangaClient>(sp =>
{
    var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient("MangaApi");
    var client = new MangaClient(httpClient) { HttpClient = httpClient };
    client.BaseUrl = apiBaseUrl;
    return client;
});
builder.Services.AddScoped<IReadingProgressClient>(sp =>
{
    var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient("MangaApi");
    var client = new ReadingProgressClient(httpClient) { HttpClient = httpClient };
    client.BaseUrl = apiBaseUrl;
    return client;
});
builder.Services.AddScoped<IChapterGroupClient>(sp =>
{
    var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient("MangaApi");
    var client = new ChapterGroupClient(httpClient) { HttpClient = httpClient };
    client.BaseUrl = apiBaseUrl;
    return client;
});
builder.Services.AddScoped<IFavoritesClient>(sp =>
{
    var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient("MangaApi");
    var client = new FavoritesClient(httpClient) { HttpClient = httpClient };
    client.BaseUrl = apiBaseUrl;
    return client;
});

builder.Services.AddScoped<MangaApiClient>();
builder.Services.AddScoped<FavoritesApiClient>();
builder.Services.AddScoped<AuthApiClient>();
builder.Services.AddSingleton<BrowserApiUrlBuilder>();

var app = builder.Build();

if (!string.IsNullOrEmpty(pathBase))
    app.UsePathBase(pathBase);

// Intercept AntiforgeryValidationException before it propagates through
// UseResponseCompression and corrupts the HTTP response stream (which Chrome
// reports as ERR_INVALID_RESPONSE). This happens after a container restart wipes
// DataProtection keys — old browser cookies can no longer be decrypted.
// Fix: delete the stale cookie and redirect so the browser gets a fresh token.
app.UseExceptionHandler(exApp =>
{
    exApp.Run(async ctx =>
    {
        var ex = ctx.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
        if (ex is Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
        {
            ctx.Response.Cookies.Delete("MangaReaderV3.Htmx.Antiforgery", new CookieOptions
            {
                Path = string.IsNullOrWhiteSpace(pathBase) ? "/" : pathBase
            });
            ctx.Response.Redirect(ctx.Request.Path + ctx.Request.QueryString);
            return;
        }

        ctx.Response.StatusCode = 500;
        await ctx.Response.WriteAsync("An unexpected error occurred.");
    });
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}


app.UseResponseCompression();

// Long-lived caching for static assets — the `asp-append-version="true"` hash on
// every <link>/<script> in _Layout.cshtml makes the URL itself change when content
// changes, so we can mark them immutable safely. Big win for slow mobile devices
// on repeat navigation.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var query = ctx.Context.Request.Query;
        var hasVersionHash = query.ContainsKey("v");
        ctx.Context.Response.Headers["Cache-Control"] = hasVersionHash
            ? "public, max-age=31536000, immutable"
            : "public, max-age=3600";
    }
});
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseMiddleware<MangaReaderV3Web.Htmx.Middleware.TokenRefreshMiddleware>();
app.UseAuthorization();

app.MapRazorPages();

app.Run();

public partial class Program { }
