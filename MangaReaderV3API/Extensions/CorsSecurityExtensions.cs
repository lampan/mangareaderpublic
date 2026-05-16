using Microsoft.Extensions.Configuration;

namespace MangaReaderAPI.Extensions
{
    public static class CorsSecurityExtensions
    {
        private static readonly string[] DefaultAllowedMethods = ["GET", "POST", "PUT", "DELETE", "OPTIONS"];
        private static readonly string[] DefaultAllowedHeaders = ["Content-Type", "Authorization"];

        public static string[] GetAllowedMethods(IConfiguration configuration)
        {
            var configured = configuration.GetSection("CORS:AllowedMethods").Get<string[]>();
            return configured is { Length: > 0 } ? configured : DefaultAllowedMethods;
        }

        public static string[] GetAllowedHeaders(IConfiguration configuration)
        {
            var configured = configuration.GetSection("CORS:AllowedHeaders").Get<string[]>();
            return configured is { Length: > 0 } ? configured : DefaultAllowedHeaders;
        }
    }
}
