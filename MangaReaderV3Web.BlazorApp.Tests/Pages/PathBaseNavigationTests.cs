using System.Text.RegularExpressions;

namespace MangaReaderV3Web.BlazorApp.Tests.Pages
{
    /// <summary>
    /// Static analysis tests that verify no Blazor component uses absolute paths
    /// (e.g., "/manga") for internal navigation. Absolute paths break when the app
    /// is hosted under a non-root PathBase (e.g., /new/) because Blazor's
    /// NavigationManager throws "URI is not contained by the base URI".
    ///
    /// All internal links must use relative paths:
    ///   - Href="manga"        (not Href="/manga")
    ///   - NavigateTo("manga") (not NavigateTo("/manga"))
    ///
    /// Exceptions: forceLoad:true (cross-app navigation) and Target="_blank" are OK.
    /// </summary>
    public partial class PathBaseNavigationTests
    {
        private static readonly string ClientPagesDir = FindProjectDirectory("MangaReaderV3Web.BlazorApp.Client");

        /// <summary>
        /// Scans all .razor files for Href="/..." patterns that would break under PathBase.
        /// Allowed exceptions: Target="_blank" on the same element (cross-app links).
        /// </summary>
        [Fact]
        public void AllRazorFiles_ShouldNotUseAbsoluteHrefPaths()
        {
            var razorFiles = Directory.GetFiles(ClientPagesDir, "*.razor", SearchOption.AllDirectories);
            var violations = new List<string>();

            // Matches: Href="/something" or href="/something" (but not href="/" alone)
            var hrefPattern = AbsoluteHrefRegex();
            // Also matches: href="@($"/something..." patterns (interpolated absolute paths)
            var interpolatedHrefPattern = InterpolatedAbsoluteHrefRegex();

            foreach (var file in razorFiles)
            {
                var lines = File.ReadAllLines(file);
                var relativePath = Path.GetRelativePath(ClientPagesDir, file);

                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];

                    // Check both patterns
                    foreach (var pattern in new[] { hrefPattern, interpolatedHrefPattern })
                    {
                        if (!pattern.IsMatch(line)) continue;

                        // Allow Target="_blank" links (they bypass Blazor routing)
                        if (line.Contains("Target=\"_blank\"", StringComparison.OrdinalIgnoreCase)) continue;
                        if (line.Contains("target=\"_blank\"", StringComparison.OrdinalIgnoreCase)) continue;

                        var match = pattern.Match(line);
                        violations.Add($"  {relativePath}:{i + 1} -> {match.Value}");
                    }
                }
            }

            Assert.True(violations.Count == 0,
                $"Found {violations.Count} absolute Href path(s) that will break under PathBase=/new/.\n" +
                $"Remove the leading '/' to make them relative:\n" +
                string.Join("\n", violations));
        }

        /// <summary>
        /// Scans all .razor files for NavigateTo("/...") calls that would break under PathBase.
        /// Allowed exceptions: forceLoad: true (intentional cross-app navigation).
        /// </summary>
        [Fact]
        public void AllRazorFiles_ShouldNotUseAbsoluteNavigateToPaths()
        {
            var razorFiles = Directory.GetFiles(ClientPagesDir, "*.razor", SearchOption.AllDirectories);
            var violations = ScanFilesForAbsoluteNavigateTo(razorFiles);

            Assert.True(violations.Count == 0,
                $"Found {violations.Count} absolute NavigateTo path(s) in .razor files that will break under PathBase=/new/.\n" +
                $"Remove the leading '/' to make them relative, or use forceLoad:true for cross-app navigation:\n" +
                string.Join("\n", violations));
        }

        /// <summary>
        /// Scans all .cs files (code-behind, services, handlers) for NavigateTo("/...") calls
        /// that would break under PathBase. This catches bugs in JwtHandler, services, etc.
        /// Allowed exceptions: forceLoad: true (intentional cross-app navigation).
        /// </summary>
        [Fact]
        public void AllCsFiles_ShouldNotUseAbsoluteNavigateToPaths()
        {
            var csFiles = Directory.GetFiles(ClientPagesDir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                         && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                         && !f.EndsWith("MangaApiClient.cs")) // Skip NSwag generated file
                .ToArray();

            var violations = ScanFilesForAbsoluteNavigateTo(csFiles);

            Assert.True(violations.Count == 0,
                $"Found {violations.Count} absolute NavigateTo path(s) in .cs files that will break under PathBase=/new/.\n" +
                $"Remove the leading '/' to make them relative, or use forceLoad:true for cross-app navigation:\n" +
                string.Join("\n", violations));
        }

        /// <summary>
        /// Scans all .cs files for absolute Href assignments (e.g., Href = "/manga")
        /// that would break under PathBase.
        /// </summary>
        [Fact]
        public void AllCsFiles_ShouldNotUseAbsoluteHrefPaths()
        {
            var csFiles = Directory.GetFiles(ClientPagesDir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                         && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                         && !f.EndsWith("MangaApiClient.cs")) // Skip NSwag generated file
                .ToArray();

            var violations = new List<string>();
            var hrefAssignPattern = CsAbsoluteHrefRegex();

            foreach (var file in csFiles)
            {
                var lines = File.ReadAllLines(file);
                var relativePath = Path.GetRelativePath(ClientPagesDir, file);

                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    if (!hrefAssignPattern.IsMatch(line)) continue;

                    var match = hrefAssignPattern.Match(line);
                    violations.Add($"  {relativePath}:{i + 1} -> {match.Value}");
                }
            }

            Assert.True(violations.Count == 0,
                $"Found {violations.Count} absolute Href path(s) in .cs files that will break under PathBase=/new/.\n" +
                $"Remove the leading '/' to make them relative:\n" +
                string.Join("\n", violations));
        }

        private List<string> ScanFilesForAbsoluteNavigateTo(string[] files)
        {
            var violations = new List<string>();
            var navigatePattern = AbsoluteNavigateToRegex();
            // Also matches interpolated: NavigateTo($"/something...")
            var interpolatedNavigatePattern = InterpolatedAbsoluteNavigateToRegex();

            foreach (var file in files)
            {
                var lines = File.ReadAllLines(file);
                var relativePath = Path.GetRelativePath(ClientPagesDir, file);

                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];

                    foreach (var pattern in new[] { navigatePattern, interpolatedNavigatePattern })
                    {
                        if (!pattern.IsMatch(line)) continue;

                        // Allow forceLoad:true (intentional full page navigation for cross-app links)
                        if (line.Contains("forceLoad: true", StringComparison.Ordinal) ||
                            line.Contains("forceLoad:true", StringComparison.Ordinal)) continue;

                        var match = pattern.Match(line);
                        violations.Add($"  {relativePath}:{i + 1} -> {match.Value}");
                    }
                }
            }

            return violations;
        }

        private static string FindProjectDirectory(string projectName)
        {
            // Walk up from test output directory to find the solution root
            var dir = AppContext.BaseDirectory;
            while (dir != null)
            {
                var candidate = Path.Combine(dir, projectName);
                if (Directory.Exists(candidate))
                    return candidate;
                dir = Directory.GetParent(dir)?.FullName;
            }

            throw new DirectoryNotFoundException(
                $"Could not find project directory '{projectName}' from '{AppContext.BaseDirectory}'");
        }

        // Matches Href="/something" or href="/something" (interpolated or literal)
        // but NOT Href="/" alone (root is OK in some contexts)
        [GeneratedRegex(@"[Hh]ref=""(?:@\(\$"")?/[a-zA-Z]")]
        private static partial Regex AbsoluteHrefRegex();

        // Matches href="@($"/something..." patterns (interpolated absolute href in Razor)
        [GeneratedRegex(@"[Hh]ref=""@\(\$""/[a-zA-Z]")]
        private static partial Regex InterpolatedAbsoluteHrefRegex();

        // Matches NavigateTo("/something") patterns (literal string)
        [GeneratedRegex(@"NavigateTo\(""/[a-zA-Z]")]
        private static partial Regex AbsoluteNavigateToRegex();

        // Matches NavigateTo($"/something...") patterns (interpolated string)
        [GeneratedRegex(@"NavigateTo\(\$""/[a-zA-Z]")]
        private static partial Regex InterpolatedAbsoluteNavigateToRegex();

        // Matches Href = "/something" or Href="/something" in C# code
        [GeneratedRegex(@"[Hh]ref\s*=\s*""/[a-zA-Z]")]
        private static partial Regex CsAbsoluteHrefRegex();
    }
}
