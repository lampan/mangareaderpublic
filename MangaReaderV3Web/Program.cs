using MangaReaderV3Web;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Identity;
using MangaReaderV3Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MudBlazor;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Configure API Http client
var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? builder.HostEnvironment.BaseAddress;
builder.Services.AddTransient<JwtHandler>();

builder.Services.AddHttpClient("Auth", client => client.BaseAddress = new Uri(apiBaseUrl));

builder.Services.AddHttpClient("MangaApi", client => client.BaseAddress = new Uri(apiBaseUrl))
    .AddHttpMessageHandler<JwtHandler>();

builder.Services.AddScoped(sp => sp.GetRequiredService<IHttpClientFactory>().CreateClient("MangaApi"));

// Register TypeScript client service
builder.Services.AddScoped<TypeScriptClientService>();

// Try to register the generated client (will be skipped if not available)
try
{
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
    builder.Services.AddScoped<IPerformanceClient>(sp =>
    {
        var client = new PerformanceClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });
    builder.Services.AddScoped<IJobHistoryClient>(sp =>
    {
        var client = new JobHistoryClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });
    builder.Services.AddScoped<IAdminClient>(sp =>
    {
        var client = new AdminClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });

    builder.Services.AddScoped<MangaReaderV3Web.Generated.IQueueManagementClient>(sp =>
    {
        var client = new MangaReaderV3Web.Generated.QueueManagementClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });

    builder.Services.AddScoped<IReadingProgressClient>(sp =>
    {
        var client = new ReadingProgressClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });

    builder.Services.AddScoped<IMangaSourceClient>(sp =>
    {
        var client = new MangaSourceClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });

    builder.Services.AddScoped<IChapterGroupClient>(sp =>
    {
        var client = new ChapterGroupClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });

    builder.Services.AddScoped<IMaintenanceClient>(sp =>
    {
        var client = new MaintenanceClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });

    builder.Services.AddScoped<IUserManagementClient>(sp =>
    {
        var client = new UserManagementClient(sp.GetRequiredService<HttpClient>());
        client.BaseUrl = apiBaseUrl;
        return client;
    });
}
catch
{
    // Generated client not available yet, service will fall back to HttpClient
    Console.WriteLine("Generated MangaClient not available yet. Run NSwag generator first.");
}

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

// Add services for manga
builder.Services.AddSingleton<MangaTransferService>();
builder.Services.AddScoped<IDisplaySettingsService, DisplaySettingsService>();
builder.Services.AddScoped<ISearchStateService, SearchStateService>();
builder.Services.AddScoped<ILocalStorageCacheService, LocalStorageCacheService>();

// Default policy gates every page once `[Authorize]` is added in _Imports.razor.
// Flip Security:RequireAuthentication to false (e.g. in tests) to bypass the gate
// without faking auth state — explicit role policies still enforce.
builder.Services.AddAuthorizationCore(options =>
{
    var requireAuth = builder.Configuration.GetValue("Security:RequireAuthentication", true);
    options.DefaultPolicy = requireAuth
        ? new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()
        : new AuthorizationPolicyBuilder().RequireAssertion(_ => true).Build();
});
builder.Services.AddScoped<JwtAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());
builder.Services.AddScoped<IAccountManagement>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());

await builder.Build().RunAsync();