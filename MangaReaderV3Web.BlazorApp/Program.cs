using MangaReaderV3Web.BlazorApp.Client.Identity;
using MangaReaderV3Web.BlazorApp.Client.Services;
using MangaReaderV3Web.BlazorApp.Components;
using MangaReaderV3Web.Generated;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// Add MudBlazor services
builder.Services.AddMudServices(config =>
{
    config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
    config.SnackbarConfiguration.PreventDuplicates = true;
    config.SnackbarConfiguration.NewestOnTop = true;
    config.SnackbarConfiguration.ShowCloseIcon = true;
    config.SnackbarConfiguration.VisibleStateDuration = 5000;
    config.SnackbarConfiguration.HideTransitionDuration = 500;
    config.SnackbarConfiguration.ShowTransitionDuration = 500;
});

// Add services to the container
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddInteractiveWebAssemblyComponents();

// Configure API HttpClient for server-side pre-rendering and reverse proxy
var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "http://localhost:5002";

builder.Services.AddHttpClient("ApiProxy", client => client.BaseAddress = new Uri(apiBaseUrl));
builder.Services.AddHttpClient("Auth", client => client.BaseAddress = new Uri(apiBaseUrl));
builder.Services.AddHttpClient("MangaApi", client => client.BaseAddress = new Uri(apiBaseUrl));
builder.Services.AddScoped(sp => sp.GetRequiredService<IHttpClientFactory>().CreateClient("MangaApi"));

// Register NSwag clients for server-side pre-rendering
builder.Services.AddScoped<IMangaClient>(sp =>
{
    var client = new MangaClient(sp.GetRequiredService<HttpClient>());
    client.BaseUrl = apiBaseUrl;
    return client;
});
builder.Services.AddScoped<IAuthClient>(sp =>
{
    var client = new AuthClient(sp.GetRequiredService<HttpClient>());
    client.BaseUrl = apiBaseUrl;
    return client;
});
builder.Services.AddScoped<IFavoritesClient>(sp =>
{
    var client = new FavoritesClient(sp.GetRequiredService<HttpClient>());
    client.BaseUrl = apiBaseUrl;
    return client;
});
builder.Services.AddScoped<IReadingProgressClient>(sp =>
{
    var client = new ReadingProgressClient(sp.GetRequiredService<HttpClient>());
    client.BaseUrl = apiBaseUrl;
    return client;
});
builder.Services.AddScoped<IChapterGroupClient>(sp =>
{
    var client = new ChapterGroupClient(sp.GetRequiredService<HttpClient>());
    client.BaseUrl = apiBaseUrl;
    return client;
});

// App services (needed for server-side pre-rendering too)
builder.Services.AddSingleton<MangaTransferService>();
builder.Services.AddScoped<IDisplaySettingsService, DisplaySettingsService>();
builder.Services.AddScoped<ISearchStateService, SearchStateService>();
builder.Services.AddScoped<ILocalStorageCacheService, LocalStorageCacheService>();

// Server pipeline auth: this app's real auth state lives in the WASM client (JWT in
// localStorage). The server here is a thin SSR shell — it doesn't actually authenticate
// users. BUT once any routable component carries [Authorize] metadata (from
// _Imports.razor), endpoint routing requires UseAuthorization() in the pipeline.
// We satisfy that with a no-op cookie scheme + permissive default policy. The real auth
// gate fires inside <AuthorizeRouteView> after WASM hydrates, where the Client's
// AddAuthorizationCore enforces RequireAuthenticatedUser via Security:RequireAuthentication.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie();
builder.Services.AddAuthorization(options =>
{
    options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAssertion(_ => true).Build();
    options.FallbackPolicy = options.DefaultPolicy;
});
builder.Services.AddScoped<JwtAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());
builder.Services.AddScoped<IAccountManagement>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());

var app = builder.Build();

// Configure the HTTP request pipeline
var pathBase = builder.Configuration["PathBase"];
if (!string.IsNullOrEmpty(pathBase))
    app.UsePathBase(pathBase);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Reverse proxy: forward /api/* requests from the browser to the API server
app.Map("/api/{**path}", async (HttpContext context, IHttpClientFactory clientFactory) =>
{
    var client = clientFactory.CreateClient("ApiProxy");
    var path = context.Request.Path + context.Request.QueryString;
    var targetUrl = new Uri(client.BaseAddress!, path);

    var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), targetUrl);

    // Forward request body for POST/PUT/PATCH
    if (context.Request.ContentLength > 0 || context.Request.ContentType != null)
    {
        request.Content = new StreamContent(context.Request.Body);
        if (context.Request.ContentType != null)
            request.Content.Headers.TryAddWithoutValidation("Content-Type", context.Request.ContentType);
    }

    // Forward auth header
    if (context.Request.Headers.TryGetValue("Authorization", out var authHeader))
        request.Headers.TryAddWithoutValidation("Authorization", authHeader.ToString());

    var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);

    context.Response.StatusCode = (int)response.StatusCode;
    if (response.Content.Headers.ContentType != null)
        context.Response.ContentType = response.Content.Headers.ContentType.ToString();
    if (response.Content.Headers.ContentLength != null)
        context.Response.ContentLength = response.Content.Headers.ContentLength;

    await response.Content.CopyToAsync(context.Response.Body);
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(MangaReaderV3Web.BlazorApp.Client.Routes).Assembly);

app.Run();
