using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class MangaDetailDownloadTests : PlaywrightFixture
    {
        private string? _testMangaId;
        private string? _testMangaWithFileId;

        // Test file mounted from Test/TestData in docker-compose.e2e.yml
        private const string TestMangaFileName = "(AC2) [Calm White (Mashiro Shirako)] Tsuyu, Natsufuku, Apart nite [English] [SDTLs].zip";
        private const string TestMangaFilePath = "/app/testdata/" + TestMangaFileName;

        [SetUp]
        public new async Task SetupAsync()
        {
            // Create a test manga WITHOUT a real file (for 404 tests)
            var testMangaTitle = $"Download Test Manga {System.Guid.NewGuid().ToString("N")[..8]}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Description = "Test manga for download tests (no file).",
                Path = $"/app/DownloadTestManga/{System.Guid.NewGuid().ToString("N")[..8]}",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow,
                TotalPages = 10
            };

            var response = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            Assert.That(response.Ok, Is.True, $"Failed to create test manga: {response.Status}");

            var json = await response.JsonAsync();
            if (json.HasValue && json.Value.TryGetProperty("mangaId", out var idProp))
            {
                _testMangaId = idProp.ToString();
            }
            Assert.That(_testMangaId, Is.Not.Null, "Failed to capture manga ID from response.");

            // Create a test manga WITH a real file (for download success tests)
            var testMangaWithFileTitle = $"Download Test With File {System.Guid.NewGuid().ToString("N")[..8]}";
            var mangaWithFileDto = new
            {
                Title = testMangaWithFileTitle,
                Description = "Test manga with real file for download tests.",
                FilePath = TestMangaFilePath,
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow,
                TotalPages = 10
            };

            var responseWithFile = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = mangaWithFileDto });
            Assert.That(responseWithFile.Ok, Is.True, $"Failed to create test manga with file: {responseWithFile.Status}");

            var jsonWithFile = await responseWithFile.JsonAsync();
            if (jsonWithFile.HasValue && jsonWithFile.Value.TryGetProperty("mangaId", out var idPropWithFile))
            {
                _testMangaWithFileId = idPropWithFile.ToString();
            }
            Assert.That(_testMangaWithFileId, Is.Not.Null, "Failed to capture manga with file ID from response.");
        }

        [Test]
        public async Task MangaDetail_DownloadButton_ShouldBeVisible()
        {
            // Act - Navigate to a manga detail page (accessible anonymously)
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");

            // Wait for page to load
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Assert - Download Archive button should be visible using data-testid
            var downloadButton = Page.GetByTestId("download-archive-btn");
            await Expect(downloadButton).ToBeVisibleAsync();

            // Verify href contains the download endpoint
            var href = await downloadButton.GetAttributeAsync("href");
            Assert.That(href, Does.Contain($"/api/Manga/{_testMangaId}/download"));
        }

        [Test]
        public async Task MangaDetail_DownloadButton_ShouldOpenInNewTab()
        {
            // Act - Navigate to a manga detail page
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Assert - Download button should have target="_blank"
            var downloadButton = Page.GetByTestId("download-archive-btn");
            var target = await downloadButton.GetAttributeAsync("target");
            Assert.That(target, Is.EqualTo("_blank"));
        }

        [Test]
        public async Task DownloadApi_ShouldReturn404_WhenFileDoesNotExist()
        {
            // Act - Call the download API directly for manga without a real file
            var response = await ApiRequest!.GetAsync($"/api/Manga/{_testMangaId}/download");

            // Assert - Should return 404 since no real file exists
            Assert.That(response.Status, Is.EqualTo(404));
        }

        [Test]
        public async Task DownloadApi_ShouldReturn404_WhenMangaDoesNotExist()
        {
            // Act - Call the download API for non-existent manga
            var response = await ApiRequest!.GetAsync("/api/Manga/999999/download");

            // Assert - Should return 404
            Assert.That(response.Status, Is.EqualTo(404));
        }

        [Test]
        public async Task DownloadApi_ShouldReturn200_WhenFileExists()
        {
            // Act - Call the download API for manga with a real file
            var response = await ApiRequest!.GetAsync($"/api/Manga/{_testMangaWithFileId}/download");

            // Assert - Should return 200 with the file
            Assert.That(response.Status, Is.EqualTo(200),
                $"Expected 200 but got {response.Status}. Make sure Test/TestData is mounted in docker-compose.e2e.yml");

            // Verify content type is zip
            var contentType = response.Headers["content-type"];
            Assert.That(contentType, Does.Contain("application/zip").Or.Contain("application/octet-stream"));

            // Verify content-disposition header contains filename
            var contentDisposition = response.Headers["content-disposition"];
            Assert.That(contentDisposition, Does.Contain(TestMangaFileName).Or.Contain("attachment"));
        }

        [Test]
        public async Task DownloadApi_ShouldReturnCorrectFileSize()
        {
            // Act - Call the download API for manga with a real file
            var response = await ApiRequest!.GetAsync($"/api/Manga/{_testMangaWithFileId}/download");

            // Assert - Response should have content
            Assert.That(response.Status, Is.EqualTo(200));

            var body = await response.BodyAsync();
            Assert.That(body.Length, Is.GreaterThan(0), "Downloaded file should have content");

            // The test file is ~23MB, so it should be at least 1MB
            Assert.That(body.Length, Is.GreaterThan(1_000_000), "Downloaded file should be substantial size");
        }
    }
}
