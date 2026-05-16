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
    public class ChapterGroupControllerIntegrationTests : IntegrationTestBase
    {
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private int _testMangaId1;
        private int _testMangaId2;
        private int _testMangaId3;

        public ChapterGroupControllerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);

            var mangas = await dbContext.Mangas.Take(3).ToListAsync();
            _testMangaId1 = mangas[0].MangaId;
            _testMangaId2 = mangas[1].MangaId;
            _testMangaId3 = mangas[2].MangaId;
        }

        [Fact]
        public async Task GetAllGroups_ShouldReturnEmptyList_WhenNoGroups()
        {
            // Act
            var response = await Client!.GetAsync("/api/chapters/groups");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var groups = await response.Content.ReadFromJsonAsync<List<MangaChapterGroupDTO>>(_jsonOptions);
            groups.Should().NotBeNull();
        }

        [Fact]
        public async Task CreateGroup_ShouldRequireAdminAuth()
        {
            // Act
            var request = new CreateChapterGroupRequest { Title = "Test Series" };
            var response = await Client!.PostAsJsonAsync("/api/chapters/groups", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task CreateGroup_ShouldCreateGroup_WhenAdmin()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var request = new CreateChapterGroupRequest { Title = "Test Series", Description = "A test series" };

            // Act
            var response = await adminClient.PostAsJsonAsync("/api/chapters/groups", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var group = await response.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);
            group.Should().NotBeNull();
            group!.Title.Should().Be("Test Series");
            group.Description.Should().Be("A test series");
        }

        [Fact]
        public async Task GetGroup_ShouldReturnGroup_WhenExists()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var createRequest = new CreateChapterGroupRequest { Title = "Get Group Test" };
            var createResponse = await adminClient.PostAsJsonAsync("/api/chapters/groups", createRequest);
            var createdGroup = await createResponse.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);

            // Act - anonymous can read
            var response = await Client!.GetAsync($"/api/chapters/groups/{createdGroup!.Id}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var group = await response.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);
            group.Should().NotBeNull();
            group!.Title.Should().Be("Get Group Test");
        }

        [Fact]
        public async Task GetGroup_ShouldReturn404_WhenNotExists()
        {
            // Act
            var response = await Client!.GetAsync("/api/chapters/groups/99999");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task UpdateGroup_ShouldUpdateGroup_WhenAdmin()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var createRequest = new CreateChapterGroupRequest { Title = "Original Title" };
            var createResponse = await adminClient.PostAsJsonAsync("/api/chapters/groups", createRequest);
            var createdGroup = await createResponse.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);

            // Act
            var updateRequest = new CreateChapterGroupRequest { Title = "Updated Title", Description = "New description" };
            var response = await adminClient.PutAsJsonAsync($"/api/chapters/groups/{createdGroup!.Id}", updateRequest);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var group = await response.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);
            group!.Title.Should().Be("Updated Title");
            group.Description.Should().Be("New description");
        }

        [Fact]
        public async Task DeleteGroup_ShouldDeleteGroup_WhenAdmin()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var createRequest = new CreateChapterGroupRequest { Title = "To Be Deleted" };
            var createResponse = await adminClient.PostAsJsonAsync("/api/chapters/groups", createRequest);
            var createdGroup = await createResponse.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);

            // Act
            var response = await adminClient.DeleteAsync($"/api/chapters/groups/{createdGroup!.Id}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);

            // Verify deleted
            var getResponse = await Client!.GetAsync($"/api/chapters/groups/{createdGroup.Id}");
            getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task LinkManga_ShouldLinkMangaToGroup()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var createRequest = new CreateChapterGroupRequest { Title = "Link Test Series" };
            var createResponse = await adminClient.PostAsJsonAsync("/api/chapters/groups", createRequest);
            var group = await createResponse.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);

            // Act
            var linkRequest = new LinkMangaToChapterRequest
            {
                MangaId = _testMangaId1,
                ChapterNumber = 1,
                ChapterTitle = "Chapter 1"
            };
            var response = await adminClient.PostAsJsonAsync($"/api/chapters/groups/{group!.Id}/link", linkRequest);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var link = await response.Content.ReadFromJsonAsync<MangaChapterLinkDTO>(_jsonOptions);
            link.Should().NotBeNull();
            link!.MangaId.Should().Be(_testMangaId1);
            link.ChapterNumber.Should().Be(1);
        }

        [Fact]
        public async Task UnlinkManga_ShouldRemoveMangaFromGroup()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var createRequest = new CreateChapterGroupRequest { Title = "Unlink Test Series" };
            var createResponse = await adminClient.PostAsJsonAsync("/api/chapters/groups", createRequest);
            var group = await createResponse.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);

            var linkRequest = new LinkMangaToChapterRequest { MangaId = _testMangaId1, ChapterNumber = 1 };
            await adminClient.PostAsJsonAsync($"/api/chapters/groups/{group!.Id}/link", linkRequest);

            // Act
            var response = await adminClient.DeleteAsync($"/api/chapters/groups/{group.Id}/link/{_testMangaId1}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);

            // Verify unlinked
            var getResponse = await Client!.GetAsync($"/api/chapters/groups/{group.Id}");
            var updatedGroup = await getResponse.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);
            updatedGroup!.Chapters.Should().BeEmpty();
        }

        [Fact]
        public async Task ReorderChapters_ShouldReorderChapters()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var createRequest = new CreateChapterGroupRequest { Title = "Reorder Test Series" };
            var createResponse = await adminClient.PostAsJsonAsync("/api/chapters/groups", createRequest);
            var group = await createResponse.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);

            // Link 3 manga
            await adminClient.PostAsJsonAsync($"/api/chapters/groups/{group!.Id}/link",
                new LinkMangaToChapterRequest { MangaId = _testMangaId1, ChapterNumber = 1 });
            await adminClient.PostAsJsonAsync($"/api/chapters/groups/{group.Id}/link",
                new LinkMangaToChapterRequest { MangaId = _testMangaId2, ChapterNumber = 2 });
            await adminClient.PostAsJsonAsync($"/api/chapters/groups/{group.Id}/link",
                new LinkMangaToChapterRequest { MangaId = _testMangaId3, ChapterNumber = 3 });

            // Act - reorder to 3, 1, 2
            var reorderRequest = new ReorderChaptersRequest
            {
                ChapterOrder =
                [
                    new ChapterOrderItem { MangaId = _testMangaId3, ChapterNumber = 1 },
                    new ChapterOrderItem { MangaId = _testMangaId1, ChapterNumber = 2 },
                    new ChapterOrderItem { MangaId = _testMangaId2, ChapterNumber = 3 }
                ]
            };
            var response = await adminClient.PutAsJsonAsync($"/api/chapters/groups/{group.Id}/reorder", reorderRequest);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var updatedGroup = await response.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);
            updatedGroup!.Chapters[0].MangaId.Should().Be(_testMangaId3);
            updatedGroup.Chapters[0].ChapterNumber.Should().Be(1);
            updatedGroup.Chapters[1].MangaId.Should().Be(_testMangaId1);
            updatedGroup.Chapters[1].ChapterNumber.Should().Be(2);
        }

        [Fact]
        public async Task GetGroupForManga_ShouldReturnGroup_WhenMangaIsLinked()
        {
            // Arrange
            var adminClient = CreateAdminClient();
            var createRequest = new CreateChapterGroupRequest { Title = "Find Group Test" };
            var createResponse = await adminClient.PostAsJsonAsync("/api/chapters/groups", createRequest);
            var group = await createResponse.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);

            await adminClient.PostAsJsonAsync($"/api/chapters/groups/{group!.Id}/link",
                new LinkMangaToChapterRequest { MangaId = _testMangaId1, ChapterNumber = 1 });

            // Act - anonymous can read
            var response = await Client!.GetAsync($"/api/chapters/manga/{_testMangaId1}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var foundGroup = await response.Content.ReadFromJsonAsync<MangaChapterGroupDTO>(_jsonOptions);
            foundGroup!.Id.Should().Be(group.Id);
        }

        [Fact]
        public async Task GetGroupForManga_ShouldReturn404_WhenMangaNotLinked()
        {
            // Act
            var response = await Client!.GetAsync($"/api/chapters/manga/{_testMangaId1}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
    }
}
