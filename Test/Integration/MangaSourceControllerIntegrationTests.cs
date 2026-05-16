using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.EntityFrameworkCore;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Controller")]
    public class MangaSourceControllerIntegrationTests : IntegrationTestBase
    {
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private int _testMangaId;

        public MangaSourceControllerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);
            _testMangaId = (await dbContext.Mangas.FirstAsync()).MangaId;
        }

        [Fact]
        public async Task GetSources_ShouldRequireAdminAuth()
        {
            // Act
            var response = await Client!.GetAsync($"/api/manga/{_testMangaId}/sources");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task GetSources_ShouldReturnEmptyList_WhenNoSources()
        {
            // Arrange
            var adminClient = CreateAdminClient();

            // Act
            var response = await adminClient.GetAsync($"/api/manga/{_testMangaId}/sources");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var sources = await response.Content.ReadFromJsonAsync<List<MangaSourceDTO>>(_jsonOptions);
            sources.Should().NotBeNull();
        }

        [Fact]
        public async Task AddSource_ShouldAddSource_WhenAdmin()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var request = new AddMangaSourceRequest
            {
                SourceName = "AniList",
                SourceId = "12345",
                SourceUrl = "https://example.com/12345"
            };

            // Act
            var response = await adminClient.PostAsJsonAsync($"/api/manga/{_testMangaId}/sources", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var source = await response.Content.ReadFromJsonAsync<MangaSourceDTO>(_jsonOptions);
            source.Should().NotBeNull();
            source!.SourceName.Should().Be("AniList");
            source.SourceId.Should().Be("12345");
            source.SyncStatus.Should().Be("NotAttempted");
        }

        [Fact]
        public async Task GetSources_ShouldReturnAddedSources()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            await adminClient.PostAsJsonAsync($"/api/manga/{_testMangaId}/sources",
                new AddMangaSourceRequest { SourceName = "AniList", SourceId = "111" });
            await adminClient.PostAsJsonAsync($"/api/manga/{_testMangaId}/sources",
                new AddMangaSourceRequest { SourceName = "MangaDex", SourceId = "222" });

            // Act
            var response = await adminClient.GetAsync($"/api/manga/{_testMangaId}/sources");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var sources = await response.Content.ReadFromJsonAsync<List<MangaSourceDTO>>(_jsonOptions);
            sources.Should().HaveCount(2);
            sources.Should().Contain(s => s.SourceName == "AniList");
            sources.Should().Contain(s => s.SourceName == "MangaDex");
        }

        [Fact]
        public async Task UpdateSyncStatus_ShouldUpdateStatus()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var addResponse = await adminClient.PostAsJsonAsync($"/api/manga/{_testMangaId}/sources",
                new AddMangaSourceRequest { SourceName = "AniList" });
            var source = await addResponse.Content.ReadFromJsonAsync<MangaSourceDTO>(_jsonOptions);

            // Act
            var updateRequest = new UpdateSourceSyncRequest
            {
                SyncStatus = "Success",
                MetadataApplied = true
            };
            var response = await adminClient.PutAsJsonAsync($"/api/manga/sources/{source!.Id}", updateRequest);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var updatedSource = await response.Content.ReadFromJsonAsync<MangaSourceDTO>(_jsonOptions);
            updatedSource!.SyncStatus.Should().Be("Success");
            updatedSource.MetadataApplied.Should().BeTrue();
            updatedSource.LastSyncAttempt.Should().NotBeNull();
        }

        [Fact]
        public async Task UpdateSyncStatus_ShouldStoreError()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var addResponse = await adminClient.PostAsJsonAsync($"/api/manga/{_testMangaId}/sources",
                new AddMangaSourceRequest { SourceName = "AniList" });
            var source = await addResponse.Content.ReadFromJsonAsync<MangaSourceDTO>(_jsonOptions);

            // Act
            var updateRequest = new UpdateSourceSyncRequest
            {
                SyncStatus = "Failed",
                SyncError = "API timeout"
            };
            var response = await adminClient.PutAsJsonAsync($"/api/manga/sources/{source!.Id}", updateRequest);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var updatedSource = await response.Content.ReadFromJsonAsync<MangaSourceDTO>(_jsonOptions);
            updatedSource!.SyncStatus.Should().Be("Failed");
            updatedSource.SyncError.Should().Be("API timeout");
        }

        [Fact]
        public async Task UpdateSyncStatus_ShouldReturn400_ForInvalidStatus()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var addResponse = await adminClient.PostAsJsonAsync($"/api/manga/{_testMangaId}/sources",
                new AddMangaSourceRequest { SourceName = "AniList" });
            var source = await addResponse.Content.ReadFromJsonAsync<MangaSourceDTO>(_jsonOptions);

            // Act
            var updateRequest = new UpdateSourceSyncRequest { SyncStatus = "InvalidStatus" };
            var response = await adminClient.PutAsJsonAsync($"/api/manga/sources/{source!.Id}", updateRequest);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task DeleteSource_ShouldDeleteSource()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var addResponse = await adminClient.PostAsJsonAsync($"/api/manga/{_testMangaId}/sources",
                new AddMangaSourceRequest { SourceName = "ToDelete" });
            var source = await addResponse.Content.ReadFromJsonAsync<MangaSourceDTO>(_jsonOptions);

            // Act
            var response = await adminClient.DeleteAsync($"/api/manga/sources/{source!.Id}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);

            // Verify deleted
            var getResponse = await adminClient.GetAsync($"/api/manga/{_testMangaId}/sources");
            var sources = await getResponse.Content.ReadFromJsonAsync<List<MangaSourceDTO>>(_jsonOptions);
            sources.Should().NotContain(s => s.SourceName == "ToDelete");
        }

        [Fact]
        public async Task GetMangasWithoutSource_ShouldReturnMangaIds()
        {
            // Arrange
            var adminClient = CreateAdminClient();

            // Act
            var response = await adminClient.GetAsync("/api/manga/sources/missing/AniList?limit=10");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var mangaIds = await response.Content.ReadFromJsonAsync<List<int>>(_jsonOptions);
            mangaIds.Should().NotBeNull();
            mangaIds.Should().Contain(_testMangaId); // Test manga has no AniList source
        }

        [Fact]
        public async Task GetMangasWithFailedSync_ShouldReturnFailedMangaIds()
        {
            // Arrange
            var adminClient = CreateAdminClient();

            // Add a failed source
            var addResponse = await adminClient.PostAsJsonAsync($"/api/manga/{_testMangaId}/sources",
                new AddMangaSourceRequest { SourceName = "TestSource" });
            var source = await addResponse.Content.ReadFromJsonAsync<MangaSourceDTO>(_jsonOptions);
            await adminClient.PutAsJsonAsync($"/api/manga/sources/{source!.Id}",
                new UpdateSourceSyncRequest { SyncStatus = "Failed", SyncError = "Test error" });

            // Act
            var response = await adminClient.GetAsync("/api/manga/sources/failed/TestSource?limit=10");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var mangaIds = await response.Content.ReadFromJsonAsync<List<int>>(_jsonOptions);
            mangaIds.Should().Contain(_testMangaId);
        }
    }
}
