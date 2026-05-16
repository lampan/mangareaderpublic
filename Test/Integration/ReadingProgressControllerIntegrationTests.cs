using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Controller")]
    public class ReadingProgressControllerIntegrationTests : AuthenticationIntegrationTestBase
    {
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private string _testUserId = null!;
        private int _testMangaId;

        public ReadingProgressControllerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        protected override async Task SeedDatabase(AppDbContext dbContext)
        {
            await base.SeedDatabase(dbContext);

            // Create test user
            using var scope = Factory!.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

            var user = new User { UserName = "progressuser", Email = "progress@test.com", EmailConfirmed = true };
            await userManager.CreateAsync(user, "Password123!");
            await userManager.AddToRoleAsync(user, "User");
            _testUserId = user.Id;

            var otherUser = new User { UserName = "otherprogressuser", Email = "progress2@test.com", EmailConfirmed = true };
            await userManager.CreateAsync(otherUser, "Password123!");
            await userManager.AddToRoleAsync(otherUser, "User");
            // Get test manga
            _testMangaId = (await dbContext.Mangas.FirstAsync()).MangaId;
        }

        private async Task<string> LoginAndGetToken(string email = "progress@test.com", string password = "Password123!")
        {
            var loginModel = new Login { Email = email, Password = password };
            var response = await Client!.PostAsJsonAsync("/api/Auth/login", loginModel);
            var tokenResponse = await response.Content.ReadFromJsonAsync<TokenResponse>(_jsonOptions);
            return tokenResponse!.AccessToken!;
        }

        [Fact]
        public async Task UpdateProgress_ShouldCreateAndReturnProgress()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            var request = new UpdateReadingProgressRequest { CurrentPage = 5 };

            // Act
            var response = await Client.PutAsJsonAsync($"/api/user/reading/progress/{_testMangaId}", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var progress = await response.Content.ReadFromJsonAsync<UserReadingProgressDTO>(_jsonOptions);
            progress.Should().NotBeNull();
            progress!.MangaId.Should().Be(_testMangaId);
            progress.CurrentPage.Should().Be(5);
        }

        [Fact]
        public async Task GetProgress_ShouldReturnProgress_WhenExists()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Create progress first
            var request = new UpdateReadingProgressRequest { CurrentPage = 10 };
            await Client.PutAsJsonAsync($"/api/user/reading/progress/{_testMangaId}", request);

            // Act
            var response = await Client.GetAsync($"/api/user/reading/progress/{_testMangaId}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var progress = await response.Content.ReadFromJsonAsync<UserReadingProgressDTO>(_jsonOptions);
            progress.Should().NotBeNull();
            progress!.CurrentPage.Should().Be(10);
        }

        [Fact]
        public async Task GetProgress_ShouldReturn404_WhenNotExists()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Act
            var response = await Client.GetAsync("/api/user/reading/progress/99999");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task GetAllProgress_ShouldReturnUserProgress()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Create progress
            var request = new UpdateReadingProgressRequest { CurrentPage = 5 };
            await Client.PutAsJsonAsync($"/api/user/reading/progress/{_testMangaId}", request);

            // Act
            var response = await Client.GetAsync("/api/user/reading/progress");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var progressList = await response.Content.ReadFromJsonAsync<List<UserReadingProgressDTO>>(_jsonOptions);
            progressList.Should().NotBeNull();
            progressList.Should().Contain(p => p.MangaId == _testMangaId);
        }

        [Fact]
        public async Task GetAllProgress_ShouldReturnBadRequest_ForInvalidPaging()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Act
            var response = await Client.GetAsync("/api/user/reading/progress?page=0&pageSize=999999");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task MarkCompleted_ShouldMarkProgressAsComplete()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Create progress first
            var request = new UpdateReadingProgressRequest { CurrentPage = 100 };
            await Client.PutAsJsonAsync($"/api/user/reading/progress/{_testMangaId}", request);

            // Act
            var response = await Client.PostAsync($"/api/user/reading/progress/{_testMangaId}/complete", null);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify
            var getResponse = await Client.GetAsync($"/api/user/reading/progress/{_testMangaId}");
            var progress = await getResponse.Content.ReadFromJsonAsync<UserReadingProgressDTO>(_jsonOptions);
            progress!.IsCompleted.Should().BeTrue();
        }

        [Fact]
        public async Task DeleteProgress_ShouldRemoveProgress()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Create progress first
            var request = new UpdateReadingProgressRequest { CurrentPage = 5 };
            await Client.PutAsJsonAsync($"/api/user/reading/progress/{_testMangaId}", request);

            // Act
            var response = await Client.DeleteAsync($"/api/user/reading/progress/{_testMangaId}");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);

            // Verify
            var getResponse = await Client.GetAsync($"/api/user/reading/progress/{_testMangaId}");
            getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task StartSession_ShouldCreateSession()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            var request = new StartReadingSessionRequest { StartPage = 1 };

            // Act
            var response = await Client.PostAsJsonAsync($"/api/user/reading/sessions/{_testMangaId}/start", request);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var session = await response.Content.ReadFromJsonAsync<UserReadingSessionDTO>(_jsonOptions);
            session.Should().NotBeNull();
            session!.MangaId.Should().Be(_testMangaId);
            session.StartPage.Should().Be(1);
            session.EndedAt.Should().BeNull();
        }

        [Fact]
        public async Task EndSession_ShouldCompleteSession()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Start session
            var startRequest = new StartReadingSessionRequest { StartPage = 1 };
            var startResponse = await Client.PostAsJsonAsync($"/api/user/reading/sessions/{_testMangaId}/start", startRequest);
            var session = await startResponse.Content.ReadFromJsonAsync<UserReadingSessionDTO>(_jsonOptions);

            // Act
            var endRequest = new EndReadingSessionRequest { EndPage = 10 };
            var response = await Client.PostAsJsonAsync($"/api/user/reading/sessions/{session!.Id}/end", endRequest);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var endedSession = await response.Content.ReadFromJsonAsync<UserReadingSessionDTO>(_jsonOptions);
            endedSession.Should().NotBeNull();
            endedSession!.EndPage.Should().Be(10);
            endedSession.EndedAt.Should().NotBeNull();
        }

        [Fact]
        public async Task EndSession_ShouldReturn404_WhenTryingToEndAnotherUsersSession()
        {
            // Arrange: Start session as second user
            var otherToken = await LoginAndGetToken("progress2@test.com", "Password123!");
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", otherToken);

            var startRequest = new StartReadingSessionRequest { StartPage = 1 };
            var startResponse = await Client.PostAsJsonAsync($"/api/user/reading/sessions/{_testMangaId}/start", startRequest);
            var otherSession = await startResponse.Content.ReadFromJsonAsync<UserReadingSessionDTO>(_jsonOptions);
            otherSession.Should().NotBeNull();

            // Act: Try ending that session as the first user
            var token = await LoginAndGetToken();
            Client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            var endRequest = new EndReadingSessionRequest { EndPage = 10 };
            var response = await Client.PostAsJsonAsync($"/api/user/reading/sessions/{otherSession!.Id}/end", endRequest);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task GetSessionHistory_ShouldReturnSessions()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Create a session
            var startRequest = new StartReadingSessionRequest { StartPage = 1 };
            var startResponse = await Client.PostAsJsonAsync($"/api/user/reading/sessions/{_testMangaId}/start", startRequest);
            var session = await startResponse.Content.ReadFromJsonAsync<UserReadingSessionDTO>(_jsonOptions);
            await Client.PostAsJsonAsync($"/api/user/reading/sessions/{session!.Id}/end", new EndReadingSessionRequest { EndPage = 5 });

            // Act
            var response = await Client.GetAsync("/api/user/reading/history");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var sessions = await response.Content.ReadFromJsonAsync<List<UserReadingSessionDTO>>(_jsonOptions);
            sessions.Should().NotBeNull();
            sessions.Should().NotBeEmpty();
        }

        [Fact]
        public async Task GetSessionHistory_ShouldReturnBadRequest_ForInvalidPaging()
        {
            // Arrange
            var token = await LoginAndGetToken();
            Client!.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            // Act
            var response = await Client.GetAsync("/api/user/reading/history?page=1&pageSize=1000");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task Endpoints_ShouldReturn401_WhenNotAuthenticated()
        {
            // Act
            var progressResponse = await Client!.GetAsync("/api/user/reading/progress");
            var historyResponse = await Client.GetAsync("/api/user/reading/history");

            // Assert
            progressResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            historyResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
    }
}
