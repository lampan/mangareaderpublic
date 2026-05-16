using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Integration;
using Xunit;

namespace Test.Services
{
    public class JobHistoryServiceTests : IDisposable
    {
        private readonly AppDbContext _dbContext;
        private readonly JobHistoryService _service;
        private readonly Mock<ILogger<JobHistoryService>> _loggerMock;
        private readonly Mock<IServiceScopeFactory> _scopeFactoryMock;
        private readonly Mock<IServiceScope> _scopeMock;
        private readonly Mock<IServiceProvider> _serviceProviderMock;

        public JobHistoryServiceTests()
        {
            var dbName = Guid.NewGuid().ToString();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .Options;

            _dbContext = new AppDbContext(options);

            _loggerMock = new Mock<ILogger<JobHistoryService>>();
            _scopeFactoryMock = new Mock<IServiceScopeFactory>();
            _scopeMock = new Mock<IServiceScope>();
            _serviceProviderMock = new Mock<IServiceProvider>();

            _scopeFactoryMock.Setup(x => x.CreateScope()).Returns(_scopeMock.Object);
            _scopeMock.Setup(x => x.ServiceProvider).Returns(_serviceProviderMock.Object);
            _serviceProviderMock.Setup(x => x.GetService(typeof(AppDbContext))).Returns(_dbContext);
            _serviceProviderMock.Setup(x => x.GetService(typeof(ILogger<JobHistoryService>))).Returns(_loggerMock.Object); // If needed by other components

            // Note: JobHistoryService resolves AppDbContext via GetRequiredService in real app, so GetService works here too
            // But we need to make sure the service provider actually returns it.
            // Using a real service provider might be easier for integration tests, but here we unit test logic.

            // Simpler approach: Use a real ServiceProvider for scope simulation
            var services = new ServiceCollection();
            services.AddDbContext<AppDbContext>(opts => opts.UseInMemoryDatabase(dbName));
            services.AddLogging();
            var sp = services.BuildServiceProvider();
            var scopeFactory = sp.GetRequiredService<IServiceScopeFactory>();

            _service = new JobHistoryService(scopeFactory, _loggerMock.Object);
            // We don't need to re-create _dbContext here since we already created it with the same options above
            // But for consistency we can use the one from SP if we wanted, but the key is they share the same DB name.
        }

        public void Dispose()
        {
            _dbContext.Dispose();
        }

        [Fact]
        public async Task StartJobAsync_ShouldCreateJobHistoryRecord()
        {
            // Arrange
            var jobName = "TestJob";
            var jobType = "Validation";
            var referenceId = "123";
            var referenceName = "Test Manga";
            var details = "Processing test manga";

            // Act
            var historyId = await _service.StartJobAsync(jobName, null, jobType, referenceId, referenceName, details);

            // Assert
            var history = await _dbContext.JobHistory.FindAsync(historyId);
            Assert.NotNull(history);
            Assert.Equal(jobName, history.JobName);
            Assert.Equal("Started", history.Status);
            Assert.Equal(jobType, history.JobType);
            Assert.Equal(referenceId, history.ReferenceId);
            Assert.Equal(referenceName, history.ReferenceName);
            Assert.Equal(details, history.Details);
            Assert.NotNull(history.JobId);
        }

        [Fact]
        public async Task CompleteJobAsync_ShouldUpdateStatusAndDuration()
        {
            // Arrange
            var historyId = await _service.StartJobAsync("TestJob");
            await Task.Delay(50); // Small delay to ensure duration > 0

            // Act
            await _service.CompleteJobAsync(historyId);

            // Assert
            var history = await _dbContext.JobHistory.FindAsync(historyId);
            Assert.NotNull(history);
            Assert.Equal("Completed", history.Status);
            Assert.NotNull(history.CompletedAt);
            Assert.True(history.DurationMs >= 0);
        }

        [Fact]
        public async Task FailJobAsync_ShouldUpdateStatusAndErrorMessage()
        {
            // Arrange
            var historyId = await _service.StartJobAsync("TestJob");
            var errorMsg = "Something went wrong";

            // Act
            await _service.FailJobAsync(historyId, errorMsg);

            // Assert
            var history = await _dbContext.JobHistory.FindAsync(historyId);
            Assert.NotNull(history);
            Assert.Equal("Failed", history.Status);
            Assert.Equal(errorMsg, history.ErrorMessage);
            Assert.NotNull(history.CompletedAt);
        }

        [Fact]
        public async Task UpdateJobDetailsAsync_ShouldUpdateStatusAndDetails()
        {
            // Arrange
            var historyId = await _service.StartJobAsync("TestJob");
            var newStatus = "Warning";
            var newDetails = "Something happened";

            // Act
            await _service.UpdateJobDetailsAsync(historyId, newStatus, newDetails);

            // Assert
            var history = await _dbContext.JobHistory.FindAsync(historyId);
            Assert.NotNull(history);
            Assert.Equal(newStatus, history.Status);
            Assert.Equal(newDetails, history.Details);
            // CompletedAt should NOT be set by UpdateJobDetailsAsync
            Assert.Null(history.CompletedAt);
        }

        [Fact]
        public async Task GetJobHistoryAsync_ShouldReturnSortedRecords()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            await Task.Delay(10);
            await _service.StartJobAsync("Job2");

            // Act
            var results = await _service.GetJobHistoryAsync(10);

            // Assert
            Assert.Equal(2, results.Count);
            Assert.Equal("Job2", results[0].JobName); // Most recent first
            Assert.Equal("Job1", results[1].JobName);
        }

        #region GetJobHistoryPagedAsync Tests

        [Fact]
        public async Task GetJobHistoryPagedAsync_ShouldReturnPagedResults()
        {
            // Arrange - create 5 jobs
            for (int i = 0; i < 5; i++)
            {
                await _service.StartJobAsync($"Job{i}", jobType: "ProcessMangaFile");
                await Task.Delay(10);
            }

            var request = new JobHistoryFilterRequest { PageNumber = 1, PageSize = 3 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(3, result.Items.Count);
            Assert.Equal(5, result.TotalCount);
            Assert.Equal(2, result.TotalPages);
            Assert.Equal(1, result.PageNumber);
            Assert.Equal(3, result.PageSize);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_SecondPage_ShouldReturnRemainingItems()
        {
            // Arrange - create 5 jobs
            for (int i = 0; i < 5; i++)
            {
                await _service.StartJobAsync($"Job{i}", jobType: "ProcessMangaFile");
                await Task.Delay(10);
            }

            var request = new JobHistoryFilterRequest { PageNumber = 2, PageSize = 3 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(2, result.Items.Count);
            Assert.Equal(5, result.TotalCount);
            Assert.Equal(2, result.PageNumber);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_FilterByStatus_ShouldReturnOnlyMatchingRecords()
        {
            // Arrange
            var id1 = await _service.StartJobAsync("Job1", jobType: "ProcessMangaFile");
            var id2 = await _service.StartJobAsync("Job2", jobType: "ProcessMangaFile");
            var id3 = await _service.StartJobAsync("Job3", jobType: "ProcessMangaFile");
            await _service.CompleteJobAsync(id1);
            await _service.FailJobAsync(id2, "error");

            var request = new JobHistoryFilterRequest { Status = "Completed" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Single(result.Items);
            Assert.Equal("Completed", result.Items[0].Status);
            Assert.Equal(1, result.TotalCount);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_FilterByStatus_Failed_ShouldReturnOnlyFailedRecords()
        {
            // Arrange
            var id1 = await _service.StartJobAsync("Job1");
            var id2 = await _service.StartJobAsync("Job2");
            await _service.CompleteJobAsync(id1);
            await _service.FailJobAsync(id2, "something broke");

            var request = new JobHistoryFilterRequest { Status = "Failed" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Single(result.Items);
            Assert.Equal("Failed", result.Items[0].Status);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_FilterByStatus_Started_ShouldReturnOnlyStartedRecords()
        {
            // Arrange
            var id1 = await _service.StartJobAsync("Job1");
            var id2 = await _service.StartJobAsync("Job2");
            await _service.CompleteJobAsync(id1);

            var request = new JobHistoryFilterRequest { Status = "Started" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Single(result.Items);
            Assert.Equal("Started", result.Items[0].Status);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_FilterByJobType_ShouldReturnOnlyMatchingType()
        {
            // Arrange
            await _service.StartJobAsync("Job1", jobType: "ProcessMangaFile");
            await _service.StartJobAsync("Job2", jobType: "ScanDirectory");
            await _service.StartJobAsync("Job3", jobType: "ProcessMangaFile");

            var request = new JobHistoryFilterRequest { JobType = "ScanDirectory" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Single(result.Items);
            Assert.Equal("ScanDirectory", result.Items[0].JobType);
            Assert.Equal(1, result.TotalCount);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_FilterBySearchText_ShouldMatchReferenceName()
        {
            // Arrange
            await _service.StartJobAsync("Job1", jobType: "ProcessMangaFile", referenceName: "Naruto Vol 1");
            await _service.StartJobAsync("Job2", jobType: "ProcessMangaFile", referenceName: "One Piece Vol 1");
            await _service.StartJobAsync("Job3", jobType: "ProcessMangaFile", referenceName: "Naruto Vol 2");

            var request = new JobHistoryFilterRequest { SearchText = "naruto" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(2, result.Items.Count);
            Assert.All(result.Items, item => Assert.Contains("Naruto", item.ReferenceName!));
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_FilterBySearchText_ShouldMatchJobName()
        {
            // Arrange
            await _service.StartJobAsync("ProcessMangaFile", jobType: "ProcessMangaFile");
            await _service.StartJobAsync("ScanDirectory", jobType: "ScanDirectory");

            var request = new JobHistoryFilterRequest { SearchText = "ScanDir" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Single(result.Items);
            Assert.Equal("ScanDirectory", result.Items[0].JobName);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_FilterBySearchText_ShouldMatchDetails()
        {
            // Arrange
            await _service.StartJobAsync("Job1", details: "Processing file at /manga/test.zip");
            await _service.StartJobAsync("Job2", details: "Scanning directory /manga/folder");

            var request = new JobHistoryFilterRequest { SearchText = "test.zip" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Single(result.Items);
            Assert.Contains("test.zip", result.Items[0].Details!);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_SearchTextCaseInsensitive()
        {
            // Arrange
            await _service.StartJobAsync("Job1", referenceName: "NARUTO Shippuden");

            var request = new JobHistoryFilterRequest { SearchText = "naruto shippuden" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Single(result.Items);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_CombinedFilters_StatusAndJobType()
        {
            // Arrange
            var id1 = await _service.StartJobAsync("Job1", jobType: "ProcessMangaFile");
            var id2 = await _service.StartJobAsync("Job2", jobType: "ScanDirectory");
            var id3 = await _service.StartJobAsync("Job3", jobType: "ProcessMangaFile");
            await _service.CompleteJobAsync(id1);
            await _service.CompleteJobAsync(id3);

            var request = new JobHistoryFilterRequest { Status = "Completed", JobType = "ProcessMangaFile" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(2, result.Items.Count);
            Assert.All(result.Items, item =>
            {
                Assert.Equal("Completed", item.Status);
                Assert.Equal("ProcessMangaFile", item.JobType);
            });
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_CombinedFilters_AllThreeFilters()
        {
            // Arrange
            var id1 = await _service.StartJobAsync("Job1", jobType: "ProcessMangaFile", referenceName: "Naruto");
            var id2 = await _service.StartJobAsync("Job2", jobType: "ProcessMangaFile", referenceName: "One Piece");
            var id3 = await _service.StartJobAsync("Job3", jobType: "ScanDirectory", referenceName: "Naruto Scan");
            await _service.CompleteJobAsync(id1);
            await _service.CompleteJobAsync(id2);

            var request = new JobHistoryFilterRequest
            {
                Status = "Completed",
                JobType = "ProcessMangaFile",
                SearchText = "naruto"
            };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Single(result.Items);
            Assert.Equal("Naruto", result.Items[0].ReferenceName);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_DefaultSort_ShouldBeStartedAtDescending()
        {
            // Arrange
            await _service.StartJobAsync("OldJob");
            await Task.Delay(10);
            await _service.StartJobAsync("NewJob");

            var request = new JobHistoryFilterRequest();

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal("NewJob", result.Items[0].JobName);
            Assert.Equal("OldJob", result.Items[1].JobName);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_SortAscending_ShouldReverseOrder()
        {
            // Arrange
            await _service.StartJobAsync("OldJob");
            await Task.Delay(10);
            await _service.StartJobAsync("NewJob");

            var request = new JobHistoryFilterRequest { Descending = false };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal("OldJob", result.Items[0].JobName);
            Assert.Equal("NewJob", result.Items[1].JobName);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_SortByJobName()
        {
            // Arrange
            await _service.StartJobAsync("Zebra");
            await _service.StartJobAsync("Alpha");
            await _service.StartJobAsync("Mango");

            var request = new JobHistoryFilterRequest { SortBy = "jobName", Descending = false };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal("Alpha", result.Items[0].JobName);
            Assert.Equal("Mango", result.Items[1].JobName);
            Assert.Equal("Zebra", result.Items[2].JobName);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_SortByStatus()
        {
            // Arrange
            var id1 = await _service.StartJobAsync("Job1");
            var id2 = await _service.StartJobAsync("Job2");
            var id3 = await _service.StartJobAsync("Job3");
            await _service.CompleteJobAsync(id1);
            await _service.FailJobAsync(id2, "err");

            var request = new JobHistoryFilterRequest { SortBy = "status", Descending = false };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(3, result.Items.Count);
            // Alphabetical: Completed < Failed < Started
            Assert.Equal("Completed", result.Items[0].Status);
            Assert.Equal("Failed", result.Items[1].Status);
            Assert.Equal("Started", result.Items[2].Status);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_PageSizeCappedAt200()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            var request = new JobHistoryFilterRequest { PageSize = 500 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(200, result.PageSize);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_PageSizeMinimumIs1()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            var request = new JobHistoryFilterRequest { PageSize = 0 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(1, result.PageSize);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_NegativePageSize_ClampedTo1()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            var request = new JobHistoryFilterRequest { PageSize = -5 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(1, result.PageSize);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_PageNumberMinimumIs1()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            var request = new JobHistoryFilterRequest { PageNumber = 0 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(1, result.PageNumber);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_NegativePageNumber_ClampedTo1()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            var request = new JobHistoryFilterRequest { PageNumber = -3 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(1, result.PageNumber);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_EmptyResult_ShouldReturnZeroTotals()
        {
            // Arrange - no jobs
            var request = new JobHistoryFilterRequest { Status = "Failed" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Empty(result.Items);
            Assert.Equal(0, result.TotalCount);
            Assert.Equal(0, result.TotalPages);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_NoFilters_ShouldReturnAllRecords()
        {
            // Arrange
            await _service.StartJobAsync("Job1", jobType: "ProcessMangaFile");
            await _service.StartJobAsync("Job2", jobType: "ScanDirectory");
            await _service.StartJobAsync("Job3", jobType: "FetchMetadata");

            var request = new JobHistoryFilterRequest();

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(3, result.Items.Count);
            Assert.Equal(3, result.TotalCount);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_NullSearchText_ShouldNotFilter()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            await _service.StartJobAsync("Job2");

            var request = new JobHistoryFilterRequest { SearchText = null };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(2, result.Items.Count);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_WhitespaceSearchText_ShouldNotFilter()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            await _service.StartJobAsync("Job2");

            var request = new JobHistoryFilterRequest { SearchText = "   " };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(2, result.Items.Count);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_NonMatchingFilter_ShouldReturnEmpty()
        {
            // Arrange
            await _service.StartJobAsync("Job1", jobType: "ProcessMangaFile");

            var request = new JobHistoryFilterRequest { JobType = "NonExistentType" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Empty(result.Items);
            Assert.Equal(0, result.TotalCount);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_BeyondLastPage_ShouldReturnEmpty()
        {
            // Arrange
            await _service.StartJobAsync("Job1");
            await _service.StartJobAsync("Job2");

            var request = new JobHistoryFilterRequest { PageNumber = 10, PageSize = 50 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Empty(result.Items);
            Assert.Equal(2, result.TotalCount); // Total still reflects actual count
            Assert.Equal(1, result.TotalPages);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_TotalPages_CalculatedCorrectly()
        {
            // Arrange - 7 items, page size 3 = 3 pages
            for (int i = 0; i < 7; i++)
                await _service.StartJobAsync($"Job{i}");

            var request = new JobHistoryFilterRequest { PageSize = 3 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(3, result.TotalPages); // ceil(7/3) = 3
            Assert.Equal(7, result.TotalCount);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_ExactPageBoundary_CorrectTotalPages()
        {
            // Arrange - 6 items, page size 3 = exactly 2 pages
            for (int i = 0; i < 6; i++)
                await _service.StartJobAsync($"Job{i}");

            var request = new JobHistoryFilterRequest { PageSize = 3 };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert
            Assert.Equal(2, result.TotalPages); // ceil(6/3) = 2
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_SearchText_NullReferenceName_ShouldNotThrow()
        {
            // Arrange - job with null referenceName
            await _service.StartJobAsync("Job1", jobType: "ProcessMangaFile");

            var request = new JobHistoryFilterRequest { SearchText = "anything" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert - should not throw, just return empty since referenceName is null
            Assert.Empty(result.Items);
        }

        [Fact]
        public async Task GetJobHistoryPagedAsync_UnknownSortBy_DefaultsToStartedAt()
        {
            // Arrange
            await _service.StartJobAsync("OldJob");
            await Task.Delay(10);
            await _service.StartJobAsync("NewJob");

            var request = new JobHistoryFilterRequest { SortBy = "nonexistent" };

            // Act
            var result = await _service.GetJobHistoryPagedAsync(request);

            // Assert - defaults to StartedAt DESC
            Assert.Equal("NewJob", result.Items[0].JobName);
        }

        #endregion
    }
}
