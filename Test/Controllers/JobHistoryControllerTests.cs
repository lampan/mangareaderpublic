using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace MangaReaderV3.Tests.Controllers
{
    public class JobHistoryControllerTests
    {
        private readonly Mock<IJobHistoryService> _mockHistoryService;
        private readonly JobHistoryController _controller;

        public JobHistoryControllerTests()
        {
            _mockHistoryService = new Mock<IJobHistoryService>();
            _controller = new JobHistoryController(_mockHistoryService.Object);
        }

        #region GET /api/admin/history (Legacy endpoint)

        [Fact]
        public async Task GetHistory_ShouldReturnOkWithList()
        {
            // Arrange
            var history = new List<JobHistory>
            {
                new() { Id = 1, JobName = "Job1", Status = "Completed", StartedAt = DateTime.UtcNow },
                new() { Id = 2, JobName = "Job2", Status = "Started", StartedAt = DateTime.UtcNow }
            };
            _mockHistoryService.Setup(s => s.GetJobHistoryAsync(50)).ReturnsAsync(history);

            // Act
            var result = await _controller.GetHistory();

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var returnedHistory = Assert.IsAssignableFrom<List<JobHistory>>(okResult.Value);
            Assert.Equal(2, returnedHistory.Count);
        }

        [Fact]
        public async Task GetHistory_WithCustomLimit_ShouldPassLimitToService()
        {
            // Arrange
            _mockHistoryService.Setup(s => s.GetJobHistoryAsync(100)).ReturnsAsync(new List<JobHistory>());

            // Act
            await _controller.GetHistory(100);

            // Assert
            _mockHistoryService.Verify(s => s.GetJobHistoryAsync(100), Times.Once);
        }

        [Fact]
        public async Task GetHistory_EmptyResult_ShouldReturnOkWithEmptyList()
        {
            // Arrange
            _mockHistoryService.Setup(s => s.GetJobHistoryAsync(50)).ReturnsAsync(new List<JobHistory>());

            // Act
            var result = await _controller.GetHistory();

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var returnedHistory = Assert.IsAssignableFrom<List<JobHistory>>(okResult.Value);
            Assert.Empty(returnedHistory);
        }

        #endregion

        #region POST /api/admin/history/search

        [Fact]
        public async Task SearchHistory_ShouldReturnOkWithPagedResult()
        {
            // Arrange
            var request = new JobHistoryFilterRequest { PageNumber = 1, PageSize = 25 };
            var pagedResult = new PagedResult<JobHistory>
            {
                Items = [new() { Id = 1, JobName = "Job1", Status = "Completed", StartedAt = DateTime.UtcNow }],
                TotalCount = 1,
                PageNumber = 1,
                PageSize = 25,
                TotalPages = 1
            };
            _mockHistoryService.Setup(s => s.GetJobHistoryPagedAsync(request)).ReturnsAsync(pagedResult);

            // Act
            var result = await _controller.SearchHistory(request);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var returned = Assert.IsType<PagedResult<JobHistory>>(okResult.Value);
            Assert.Single(returned.Items);
            Assert.Equal(1, returned.TotalCount);
        }

        [Fact]
        public async Task SearchHistory_WithStatusFilter_ShouldPassRequestToService()
        {
            // Arrange
            var request = new JobHistoryFilterRequest { Status = "Failed" };
            _mockHistoryService.Setup(s => s.GetJobHistoryPagedAsync(request))
                .ReturnsAsync(new PagedResult<JobHistory>());

            // Act
            await _controller.SearchHistory(request);

            // Assert
            _mockHistoryService.Verify(s => s.GetJobHistoryPagedAsync(
                It.Is<JobHistoryFilterRequest>(r => r.Status == "Failed")), Times.Once);
        }

        [Fact]
        public async Task SearchHistory_WithJobTypeFilter_ShouldPassRequestToService()
        {
            // Arrange
            var request = new JobHistoryFilterRequest { JobType = "ProcessMangaFile" };
            _mockHistoryService.Setup(s => s.GetJobHistoryPagedAsync(request))
                .ReturnsAsync(new PagedResult<JobHistory>());

            // Act
            await _controller.SearchHistory(request);

            // Assert
            _mockHistoryService.Verify(s => s.GetJobHistoryPagedAsync(
                It.Is<JobHistoryFilterRequest>(r => r.JobType == "ProcessMangaFile")), Times.Once);
        }

        [Fact]
        public async Task SearchHistory_WithSearchText_ShouldPassRequestToService()
        {
            // Arrange
            var request = new JobHistoryFilterRequest { SearchText = "Naruto" };
            _mockHistoryService.Setup(s => s.GetJobHistoryPagedAsync(request))
                .ReturnsAsync(new PagedResult<JobHistory>());

            // Act
            await _controller.SearchHistory(request);

            // Assert
            _mockHistoryService.Verify(s => s.GetJobHistoryPagedAsync(
                It.Is<JobHistoryFilterRequest>(r => r.SearchText == "Naruto")), Times.Once);
        }

        [Fact]
        public async Task SearchHistory_WithAllFilters_ShouldPassAllToService()
        {
            // Arrange
            var request = new JobHistoryFilterRequest
            {
                SearchText = "test",
                Status = "Completed",
                JobType = "ScanDirectory",
                SortBy = "durationMs",
                Descending = false,
                PageNumber = 2,
                PageSize = 100
            };
            _mockHistoryService.Setup(s => s.GetJobHistoryPagedAsync(request))
                .ReturnsAsync(new PagedResult<JobHistory>());

            // Act
            await _controller.SearchHistory(request);

            // Assert
            _mockHistoryService.Verify(s => s.GetJobHistoryPagedAsync(
                It.Is<JobHistoryFilterRequest>(r =>
                    r.SearchText == "test" &&
                    r.Status == "Completed" &&
                    r.JobType == "ScanDirectory" &&
                    r.SortBy == "durationMs" &&
                    r.Descending == false &&
                    r.PageNumber == 2 &&
                    r.PageSize == 100
                )), Times.Once);
        }

        [Fact]
        public async Task SearchHistory_EmptyResult_ShouldReturnOkWithEmptyPagedResult()
        {
            // Arrange
            var request = new JobHistoryFilterRequest { Status = "NonExistent" };
            var pagedResult = new PagedResult<JobHistory>
            {
                Items = [],
                TotalCount = 0,
                PageNumber = 1,
                PageSize = 50,
                TotalPages = 0
            };
            _mockHistoryService.Setup(s => s.GetJobHistoryPagedAsync(request)).ReturnsAsync(pagedResult);

            // Act
            var result = await _controller.SearchHistory(request);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var returned = Assert.IsType<PagedResult<JobHistory>>(okResult.Value);
            Assert.Empty(returned.Items);
            Assert.Equal(0, returned.TotalCount);
        }

        [Fact]
        public async Task SearchHistory_MultiplePages_ShouldReturnCorrectPageInfo()
        {
            // Arrange
            var request = new JobHistoryFilterRequest { PageNumber = 2, PageSize = 10 };
            var items = Enumerable.Range(1, 10).Select(i => new JobHistory
            {
                Id = i,
                JobName = $"Job{i}",
                Status = "Completed",
                StartedAt = DateTime.UtcNow
            }).ToList();
            var pagedResult = new PagedResult<JobHistory>
            {
                Items = items,
                TotalCount = 25,
                PageNumber = 2,
                PageSize = 10,
                TotalPages = 3
            };
            _mockHistoryService.Setup(s => s.GetJobHistoryPagedAsync(request)).ReturnsAsync(pagedResult);

            // Act
            var result = await _controller.SearchHistory(request);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var returned = Assert.IsType<PagedResult<JobHistory>>(okResult.Value);
            Assert.Equal(10, returned.Items.Count);
            Assert.Equal(25, returned.TotalCount);
            Assert.Equal(2, returned.PageNumber);
            Assert.Equal(3, returned.TotalPages);
        }

        #endregion

        #region DTO Default Values

        [Fact]
        public void JobHistoryFilterRequest_DefaultValues_ShouldBeCorrect()
        {
            var request = new JobHistoryFilterRequest();

            Assert.Null(request.SearchText);
            Assert.Null(request.Status);
            Assert.Null(request.JobType);
            Assert.Equal("startedAt", request.SortBy);
            Assert.True(request.Descending);
            Assert.Equal(1, request.PageNumber);
            Assert.Equal(50, request.PageSize);
        }

        #endregion
    }
}
