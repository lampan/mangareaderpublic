using Microsoft.Extensions.Hosting;

namespace MangaReaderAPI.Extensions
{
    public static class JwtSecurityExtensions
    {
        public static bool ShouldRequireHttpsMetadata(IHostEnvironment environment, bool isTestEnvironment)
        {
            return !environment.IsDevelopment() && !isTestEnvironment;
        }
    }
}
