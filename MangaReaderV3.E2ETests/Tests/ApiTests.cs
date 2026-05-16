using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public class ApiTests : PlaywrightFixture
    {
        [Test]
        public async Task Should_Create_And_Retrieve_Manga_Via_ApiAsync()
        {
            // Arrange
            var testMangaTitle = $"API Test Manga {System.Guid.NewGuid()}";
            var mangaPayload = new
            {
                Title = testMangaTitle,
                Path = "/app/MangaFolder/ApiTestManga",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow
            };



            // Act 1: CREATE
            var createResponse = await ApiRequest.PostAsync("/api/Manga", new() { DataObject = mangaPayload });

            // Assert 1: Creation Success
            Assert.That(createResponse.Ok, Is.True, $"Failed to create manga. Status: {createResponse.Status} {createResponse.StatusText}");
            var createJson = await createResponse.JsonAsync();

            // Depending on API, it might return the Created Object or just 200 OK.
            // Let's inspect the response.
            JsonElement? createdManga = null;

            // Handle different potential response shapes
            if (createJson.HasValue)
            {
                createdManga = createJson.Value;
            }

            // Act 2: RETRIEVE (Verify Persistence)
            // If the create response has an ID, use it. Otherwise, we might have to search or list.
            // Usually POST returns the created resource.
            // Let's assume standard REST: returns object with Id.
            string? mangaId = null;

            if (createdManga.HasValue)
            {
                if (createdManga.Value.TryGetProperty("mangaId", out var idProp))
                {
                    mangaId = idProp.ToString();
                }
                else if (createdManga.Value.TryGetProperty("id", out var idProp2))
                {
                    mangaId = idProp2.ToString();
                }
            }

            Assert.That(mangaId, Is.Not.Null.Or.Empty, "Could not extract MangaId from Create response.");


            // Act 3: GET BY ID
            var getResponse = await ApiRequest.GetAsync($"/api/Manga/{mangaId}?includeDetails=false");
            Assert.That(getResponse.Ok, Is.True, $"Failed to retrieve created manga. Status: {getResponse.Status}");

            var getJson = await getResponse.JsonAsync();
            Assert.That(getJson.HasValue, Is.True, "GET response body is empty");

            var retrievedManga = getJson.Value;
            var retrievedTitle = retrievedManga.GetProperty("title").GetString(); // JsonElement is case-sensitive, usually API returns camelCase "title" or PascalCase "Title" depending on config.
                                                                                  // Usually ASP.NET Core defaults to camelCase.

            // Assert 2: Data Correctness
            // Handling potential case sensitivity by checking case-insensitive match if needed, but let's try exact property access first.
            // Inspecting `MangaListTests.cs` doesn't show property access, only search.
            // Let's try case-insensitive property lookup if possible or just try lowercase "title".

            string? actualTitle = null;
            if (retrievedManga.TryGetProperty("title", out var t1)) actualTitle = t1.GetString();
            else if (retrievedManga.TryGetProperty("Title", out var t2)) actualTitle = t2.GetString();

            Assert.That(actualTitle, Is.EqualTo(testMangaTitle), "Retrieved manga title does not match created title.");


        }
    }
}