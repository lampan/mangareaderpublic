using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.Pages.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using MudBlazor;
using MudBlazor.Services;
using System.Net;
using System.Security.Claims;

namespace MangaReaderV3Web.UnitTests.Pages.Admin
{
    public class QueueManagementTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<IJobHistoryClient> _mockJobHistoryClient;
        private readonly Mock<IQueueManagementClient> _mockQueueClient;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly Mock<HttpMessageHandler> _mockHttpHandler;

        public QueueManagementTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockSnackbar = new Mock<ISnackbar>();
            _mockJobHistoryClient = new Mock<IJobHistoryClient>();
            _mockQueueClient = new Mock<IQueueManagementClient>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _mockHttpHandler = new Mock<HttpMessageHandler>();

            SetupAdminAuth();
            SetupDefaultMocks();

            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockJobHistoryClient.Object);
            _ctx.Services.AddSingleton(_mockQueueClient.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton<IAuthorizationPolicyProvider, DefaultAuthorizationPolicyProvider>();
            _ctx.Services.AddSingleton<IAuthorizationService, DefaultAuthorizationService>();

            var httpClient = new HttpClient(_mockHttpHandler.Object)
            {
                BaseAddress = new Uri("http://localhost/")
            };
            _ctx.Services.AddSingleton(httpClient);
        }

        private void SetupAdminAuth()
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, "admin"),
                new(ClaimTypes.Role, "Admin")
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);
        }

        private void SetupDefaultMocks()
        {
            var defaultResult = new PagedResultOfJobHistory
            {
                Items = new List<JobHistory>(),
                TotalCount = 0,
                PageNumber = 1,
                PageSize = 50,
                TotalPages = 0
            };
            // Both overloads - NSwag single-param calls the two-param internally
            _mockJobHistoryClient
                .Setup(c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(defaultResult);
            _mockJobHistoryClient
                .Setup(c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>()))
                .ReturnsAsync(defaultResult);

            _mockQueueClient
                .Setup(c => c.GetPendingJobsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PendingJobDto>());
            _mockQueueClient
                .Setup(c => c.GetPendingJobsAsync())
                .ReturnsAsync(new List<PendingJobDto>());

            _mockHttpHandler.Protected()
                .Setup<Task<HttpResponseMessage>>("SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[]")
                });
        }

        private void SetupHistoryResult(List<JobHistory> items, int totalCount, int totalPages, int pageNumber = 1, int pageSize = 50)
        {
            var result = new PagedResultOfJobHistory
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalPages = totalPages
            };
            _mockJobHistoryClient
                .Setup(c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(result);
            _mockJobHistoryClient
                .Setup(c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>()))
                .ReturnsAsync(result);
        }

        private IRenderedComponent<QueueManagement> RenderPage()
        {
            _ctx.Render<MudPopoverProvider>();
            return _ctx.Render<QueueManagement>();
        }

        public async ValueTask DisposeAsync()
        {
            await Task.CompletedTask;
            _ctx.Dispose();
        }

        #region Page Structure Tests

        [Fact]
        public void ShouldRender_PageTitle()
        {
            var cut = RenderPage();
            Assert.Contains("Queue Management", cut.Markup);
        }

        [Fact]
        public void ShouldRender_AllThreeTabHeaders()
        {
            var cut = RenderPage();
            Assert.Contains("Active Queues", cut.Markup);
            Assert.Contains("Pending Jobs", cut.Markup);
            Assert.Contains("Job History", cut.Markup);
        }

        [Fact]
        public void ShouldRender_BusControlButtons()
        {
            var cut = RenderPage();
            Assert.Contains("Start Bus", cut.Markup);
            Assert.Contains("Stop Bus", cut.Markup);
        }

        #endregion

        #region Active Queues Tab Tests (default active tab)

        [Fact]
        public void ActiveQueuesTab_ShouldRender_TableHeaders()
        {
            var cut = RenderPage();

            Assert.Contains("Name", cut.Markup);
            Assert.Contains("State", cut.Markup);
            Assert.Contains("Total Messages", cut.Markup);
            Assert.Contains("Ready", cut.Markup);
            Assert.Contains("Consumers", cut.Markup);
        }

        #endregion

        #region Data Loading Tests - Admin User

        [Fact]
        public void Admin_ShouldCallSearchHistory_OnInitialize()
        {
            RenderPage();

            // Verify either overload was called
            _mockJobHistoryClient.Verify(
                c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>()),
                Times.AtLeastOnce);
        }

        [Fact]
        public void Admin_ShouldPassDefaultRequest_OnInitialize()
        {
            RenderPage();

            _mockJobHistoryClient.Verify(
                c => c.SearchHistoryAsync(
                    It.Is<JobHistoryFilterRequest>(r =>
                        r.PageNumber == 1 &&
                        r.PageSize == 50 &&
                        r.Descending == true &&
                        r.SortBy == "startedAt" &&
                        r.SearchText == null &&
                        r.Status == null &&
                        r.JobType == null)),
                Times.AtLeastOnce);
        }

        [Fact]
        public void Admin_ShouldCallGetPendingJobs_OnInitialize()
        {
            RenderPage();

            _mockQueueClient.Verify(
                c => c.GetPendingJobsAsync(),
                Times.AtLeastOnce);
        }

        [Fact]
        public void Admin_ShouldLoadQueues_OnInitialize()
        {
            RenderPage();

            // HTTP call for queues
            _mockHttpHandler.Protected().Verify(
                "SendAsync",
                Times.AtLeastOnce(),
                ItExpr.Is<HttpRequestMessage>(r => r.RequestUri!.PathAndQuery.Contains("api/admin/queues")),
                ItExpr.IsAny<CancellationToken>());
        }

        #endregion

        #region Non-Admin Tests

        [Fact]
        public void NonAdmin_ShouldNotLoadData()
        {
            // Arrange - non-admin user
            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, "regularuser"),
                new(ClaimTypes.Role, "User")
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Act
            var cut = RenderPage();

            // Assert - search should not be called for non-admin
            _mockJobHistoryClient.Verify(
                c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>()),
                Times.Never);
            _mockJobHistoryClient.Verify(
                c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public void NonAdmin_ShouldNotLoadPendingJobs()
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, "regularuser"),
                new(ClaimTypes.Role, "User")
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            var cut = RenderPage();

            _mockQueueClient.Verify(
                c => c.GetPendingJobsAsync(),
                Times.Never);
            _mockQueueClient.Verify(
                c => c.GetPendingJobsAsync(It.IsAny<CancellationToken>()),
                Times.Never);
        }

        #endregion

        #region Error Handling Tests

        [Fact]
        public void ShouldNotCrash_WhenSearchHistoryThrows()
        {
            _mockJobHistoryClient
                .Setup(c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>()))
                .ThrowsAsync(new Exception("Network error"));
            _mockJobHistoryClient
                .Setup(c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("Network error"));

            var cut = RenderPage();
            Assert.NotNull(cut);
            Assert.Contains("Queue Management", cut.Markup);
        }

        [Fact]
        public void ShouldNotCrash_WhenPendingJobsThrows()
        {
            _mockQueueClient
                .Setup(c => c.GetPendingJobsAsync())
                .ThrowsAsync(new Exception("Network error"));
            _mockQueueClient
                .Setup(c => c.GetPendingJobsAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("Network error"));

            var cut = RenderPage();
            Assert.NotNull(cut);
            Assert.Contains("Queue Management", cut.Markup);
        }

        [Fact]
        public void ShouldNotCrash_WhenQueuesHttpFails()
        {
            _mockHttpHandler.Protected()
                .Setup<Task<HttpResponseMessage>>("SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ThrowsAsync(new HttpRequestException("Connection refused"));

            var cut = RenderPage();
            Assert.NotNull(cut);
            Assert.Contains("Queue Management", cut.Markup);
        }

        [Fact]
        public void ShouldNotCrash_WhenAllServicesThrow()
        {
            _mockJobHistoryClient
                .Setup(c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>()))
                .ThrowsAsync(new Exception("error"));
            _mockJobHistoryClient
                .Setup(c => c.SearchHistoryAsync(It.IsAny<JobHistoryFilterRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("error"));
            _mockQueueClient
                .Setup(c => c.GetPendingJobsAsync())
                .ThrowsAsync(new Exception("error"));
            _mockQueueClient
                .Setup(c => c.GetPendingJobsAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("error"));
            _mockHttpHandler.Protected()
                .Setup<Task<HttpResponseMessage>>("SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ThrowsAsync(new Exception("error"));

            var cut = RenderPage();
            Assert.NotNull(cut);
        }

        #endregion
    }
}
