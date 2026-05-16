using Microsoft.Extensions.Configuration;

namespace MangaReaderV3Web.Htmx.Services;

public class BrowserApiUrlBuilder
{
    private readonly string _basePath;

    public BrowserApiUrlBuilder(IConfiguration configuration)
    {
        _basePath = NormalizeBase(configuration["BrowserApiBaseUrl"]);
    }

    public BrowserApiUrlBuilder(string? browserApiBaseUrl)
    {
        _basePath = NormalizeBase(browserApiBaseUrl);
    }

    public string For(string relativePath)
    {
        var clean = relativePath.TrimStart('/');
        clean = StripApiPrefixIfBaseAlreadyTargetsApi(clean);
        if (string.IsNullOrWhiteSpace(clean))
            return _basePath;

        if (Uri.TryCreate(_basePath, UriKind.Absolute, out var absoluteBase))
            return new Uri(EnsureDirectoryBase(absoluteBase), clean).ToString();

        return $"{_basePath.TrimEnd('/')}/{clean}";
    }

    private static Uri EnsureDirectoryBase(Uri absoluteBase)
    {
        if (absoluteBase.AbsolutePath.EndsWith('/'))
            return absoluteBase;

        var builder = new UriBuilder(absoluteBase)
        {
            Path = $"{absoluteBase.AbsolutePath}/"
        };
        return builder.Uri;
    }

    private string StripApiPrefixIfBaseAlreadyTargetsApi(string cleanPath)
    {
        if (!cleanPath.StartsWith("api/", StringComparison.OrdinalIgnoreCase))
            return cleanPath;

        if (_basePath.Equals("/api", StringComparison.OrdinalIgnoreCase))
            return cleanPath[4..];

        if (Uri.TryCreate(_basePath, UriKind.Absolute, out var absoluteBase))
        {
            var basePath = absoluteBase.AbsolutePath.TrimEnd('/');
            if (basePath.EndsWith("/api", StringComparison.OrdinalIgnoreCase))
                return cleanPath[4..];
        }

        return cleanPath;
    }

    private static string NormalizeBase(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "/api";

        var trimmed = raw.Trim();
        if (trimmed.EndsWith('/'))
            trimmed = trimmed[..^1];

        return trimmed;
    }
}
