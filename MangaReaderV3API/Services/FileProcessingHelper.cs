using System.Text.RegularExpressions;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace MangaReaderAPI.Services
{
    public class FileProcessingHelper : IFileProcessingHelper
    {
        private readonly ILogger<FileProcessingHelper> _logger;
        private static readonly string[] LanguageTags = new[]
        {
            "JP", "JPN", "Japanese",
            "EN", "ENG", "English",
            "CN", "CHN", "Chinese",
            "KR", "KOR", "Korean",
            "French", "German", "Italian", "Spanish"
        };

        public FileProcessingHelper(ILogger<FileProcessingHelper> logger)
        {
            _logger = logger;
        }

        public string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return path;
            }

            _logger.LogDebug("Normalizing path: {Path}", path);

            // Don't treat URLs as file paths.
            if (Uri.TryCreate(path, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                return path;
            }

            // Detect UNC paths (\\server\share) before normalization
            bool isUnc = path.StartsWith(@"\\") || path.StartsWith("//");

            string normalizedPath = path.Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);

            // Canonicalize to absolute path so the same file isn't stored as both relative and absolute.
            normalizedPath = Path.GetFullPath(normalizedPath);

            normalizedPath = RemoveDuplicateSeparators(normalizedPath, Path.DirectorySeparatorChar);

            // Re-prepend UNC prefix if it was stripped by duplicate separator removal
            if (isUnc && !normalizedPath.StartsWith($"{Path.DirectorySeparatorChar}{Path.DirectorySeparatorChar}"))
            {
                normalizedPath = $"{Path.DirectorySeparatorChar}{Path.DirectorySeparatorChar}{normalizedPath.TrimStart(Path.DirectorySeparatorChar)}";
            }

            _logger.LogDebug("Normalized path result: {NormalizedPath}", normalizedPath);

            return normalizedPath;
        }

        public string SanitizeFilename(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return filename;

            // Get invalid characters for the current filesystem
            var invalidChars = Path.GetInvalidFileNameChars();

            // Add some extra insurance for common across-OS forbidden characters if not already present
            var forbiddenChars = new HashSet<char>(invalidChars) { ':', '/', '\\', '*', '?', '"', '<', '>', '|' };

            var sanitized = new string(filename
                .Select(c => forbiddenChars.Contains(c) ? '-' : c)
                .ToArray());

            // Remove any duplicate dashes created by replacement
            while (sanitized.Contains("--"))
            {
                sanitized = sanitized.Replace("--", "-");
            }

            return sanitized.Trim('-', ' ');
        }

        private static string RemoveDuplicateSeparators(string path, char separator)
        {
            string doubleSeparator = new string(separator, 2);
            while (path.Contains(doubleSeparator))
            {
                path = path.Replace(doubleSeparator, separator.ToString());
            }
            return path;
        }
    }
}
