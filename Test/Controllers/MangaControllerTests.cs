using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using Moq;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Controllers
{
    public class MangaControllerTests
    {
        private readonly Mock<IMangaRepository> _mockRepository;
        private readonly Mock<IMangaPageService> _mockPageService;
        private readonly Mock<IPublishEndpoint> _mockPublishEndpoint;
        private readonly Mock<IPendingJobService> _mockPendingJobService;
        private readonly Mock<IMangaApiMetadataService> _mockMetadataService;
        private readonly Mock<ISystemConfigService> _mockConfigService;
        private readonly Mock<ILogger<MangaController>> _mockLogger;
        private readonly MangaController _controller;
        private readonly MangaTestDataGenerator _dataGenerator;
        private readonly ITestOutputHelper _testOutput;

        public MangaControllerTests(ITestOutputHelper testOutput)
        {
            _testOutput = testOutput;
            _mockRepository = new Mock<IMangaRepository>();
            _mockLogger = new Mock<ILogger<MangaController>>();
            _mockPageService = new Mock<IMangaPageService>();
            _mockPublishEndpoint = new Mock<IPublishEndpoint>();
            _mockPendingJobService = new Mock<IPendingJobService>();
            _mockMetadataService = new Mock<IMangaApiMetadataService>();
            _mockConfigService = new Mock<ISystemConfigService>();
            _mockConfigService
                .Setup(s => s.GetValue("AniListApi.Enabled", false))
                .Returns(true);
            _controller = new MangaController(
                _mockRepository.Object,
                _mockPageService.Object,
                _mockPublishEndpoint.Object,
                _mockPendingJobService.Object,
                _mockMetadataService.Object,
                _mockConfigService.Object,
                _mockLogger.Object);
            _dataGenerator = new MangaTestDataGenerator();
        }

        [Fact]
        public async Task GetAll_ShouldReturnOkResult_WithAllMangas()
        {
            // Arrange
            var mangas = new List<Manga>();
            for (int i = 0; i < 5; i++)
            {
                mangas.Add(_dataGenerator.GenerateCompleteManga(i + 1));
            }
            var expectedMangas = mangas.Select(m => m.ToDto()).ToList();

            _mockRepository.Setup(repo => repo.GetPagedAsync(1, 100, false))
                .ReturnsAsync((expectedMangas, expectedMangas.Count));

            // Act
            var result = await _controller.GetAll();

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var returnedMangas = okResult.Value.Should().BeAssignableTo<IEnumerable<MangaDTO>>().Subject;
            returnedMangas.Should().HaveCount(expectedMangas.Count);
            foreach (var expectedManga in expectedMangas)
            {
                returnedMangas.Should().Contain(m => m.MangaId == expectedManga.MangaId);
            }

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetPagedAsync(1, 100, false), Times.Once);
        }

        [Fact]
        public async Task GetAll_ShouldThrowException_WhenExceptionOccurs()
        {
            // Arrange
            _mockRepository.Setup(repo => repo.GetPagedAsync(1, 100, false))
                .ThrowsAsync(new Exception("Test exception"));

            // Act & Assert
            await Assert.ThrowsAsync<Exception>(() => _controller.GetAll());

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetPagedAsync(1, 100, false), Times.Once);
        }

        [Fact]
        public async Task GetAll_ShouldReturnBadRequest_WhenPageSizeIsInvalid()
        {
            // Act
            var result = await _controller.GetAll(pageNumber: 1, pageSize: 101);

            // Assert
            result.Result.Should().BeOfType<BadRequestObjectResult>();
            _mockRepository.Verify(repo => repo.GetPagedAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task GetById_ShouldReturnOkResult_WithManga_WhenMangaExists()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga(1, "Test Manga with Detailed Metadata");
            var expectedMangaDto = manga.ToDto();

            _mockRepository.Setup(repo => repo.GetByIdAsync(1, false))
                .ReturnsAsync(expectedMangaDto);

            // Act
            var result = await _controller.GetById(1);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var returnedManga = okResult.Value.Should().BeAssignableTo<MangaDTO>().Subject;
            returnedManga.MangaId.Should().Be(expectedMangaDto.MangaId);
            returnedManga.Title.Should().Be(expectedMangaDto.Title);
            returnedManga.FileHash.Should().Be(expectedMangaDto.FileHash);

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetByIdAsync(1, false), Times.Once);
        }

        [Fact]
        public async Task GetById_ShouldReturnNotFound_WhenMangaDoesNotExist()
        {
            // Arrange
            _mockRepository.Setup(repo => repo.GetByIdAsync(1, false))
                .ReturnsAsync((MangaDTO?)null);

            // Act
            var result = await _controller.GetById(1);

            // Assert
            result.Result.Should().BeOfType<NotFoundObjectResult>();

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetByIdAsync(1, false), Times.Once);
        }

        [Fact]
        public async Task GetById_ShouldThrowException_WhenExceptionOccurs()
        {
            // Arrange
            _mockRepository.Setup(repo => repo.GetByIdAsync(1, false))
                .ThrowsAsync(new Exception("Test exception"));

            // Act & Assert
            await Assert.ThrowsAsync<Exception>(() => _controller.GetById(1));

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetByIdAsync(1, false), Times.Once);
        }

        [Fact]
        public async Task GetByTag_ShouldReturnOkResult_WithMangas()
        {
            // Arrange
            var tag = _dataGenerator.GenerateTag();
            var mangas = new List<Manga>();
            for (int i = 0; i < 3; i++)
            {
                mangas.Add(_dataGenerator.GenerateCompleteManga(i + 1));
            }
            var expectedMangas = mangas.Select(m => m.ToDto()).ToList();

            foreach (var manga in expectedMangas)
            {
                manga.MangaTags = new List<MangaTagDto>
                {
                    new MangaTagDto
                    {
                        TagId = tag.TagId,
                        TagName = tag.TagName
                    }
                };
            }

            _mockRepository.Setup(repo => repo.GetByTagAsync(tag.TagId, false))
                .ReturnsAsync(expectedMangas);

            // Act
            var result = await _controller.GetByTag(tag.TagId);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var returnedMangas = okResult.Value.Should().BeAssignableTo<IEnumerable<MangaDTO>>().Subject;
            returnedMangas.Should().HaveCount(expectedMangas.Count);
            foreach (var expectedManga in expectedMangas)
            {
                returnedMangas.Should().Contain(m => m.MangaId == expectedManga.MangaId);
                returnedMangas.First(m => m.MangaId == expectedManga.MangaId).MangaTags
                    .Should().Contain(t => t.TagId == tag.TagId);
            }

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetByTagAsync(tag.TagId, false), Times.Once);
        }

        [Fact]
        public async Task GetByAuthor_ShouldReturnOkResult_WithMangas()
        {
            // Arrange
            var author = _dataGenerator.GenerateAuthor();
            var mangas = new List<Manga>();
            for (int i = 0; i < 3; i++)
            {
                mangas.Add(_dataGenerator.GenerateCompleteManga(i + 1));
            }
            var expectedMangas = mangas.Select(m => m.ToDto()).ToList();

            foreach (var manga in expectedMangas)
            {
                manga.MangaAuthors = new List<MangaAuthorDTO>
                {
                    new MangaAuthorDTO
                    {
                        AuthorId = author.AuthorId,
                        Name = author.Name
                    }
                };
            }

            _mockRepository.Setup(repo => repo.GetByAuthorAsync(author.AuthorId, false))
                .ReturnsAsync(expectedMangas);

            // Act
            var result = await _controller.GetByAuthor(author.AuthorId);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var returnedMangas = okResult.Value.Should().BeAssignableTo<IEnumerable<MangaDTO>>().Subject;
            returnedMangas.Should().HaveCount(expectedMangas.Count);
            foreach (var expectedManga in expectedMangas)
            {
                returnedMangas.Should().Contain(m => m.MangaId == expectedManga.MangaId);
                returnedMangas.First(m => m.MangaId == expectedManga.MangaId).MangaAuthors
                    .Should().Contain(a => a.AuthorId == author.AuthorId);
            }

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetByAuthorAsync(author.AuthorId, false), Times.Once);
        }

        [Fact]
        public async Task GetBySeries_ShouldReturnOkResult_WithMangas()
        {
            // Arrange
            var series = _dataGenerator.GenerateSeries();
            var mangas = new List<Manga>();
            for (int i = 0; i < 3; i++)
            {
                mangas.Add(_dataGenerator.GenerateCompleteManga(i + 1));
            }
            var expectedMangas = mangas.Select(m => m.ToDto()).ToList();

            foreach (var manga in expectedMangas)
            {
                manga.MangaSeries = new List<MangaSeriesDTO>
                {
                    new MangaSeriesDTO
                    {
                        SeriesId = series.SeriesId,
                        Name = series.Name
                    }
                };
            }

            _mockRepository.Setup(repo => repo.GetBySeriesAsync(series.SeriesId, false))
                .ReturnsAsync(expectedMangas);

            // Act
            var result = await _controller.GetBySeries(series.SeriesId);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var returnedMangas = okResult.Value.Should().BeAssignableTo<IEnumerable<MangaDTO>>().Subject;
            returnedMangas.Should().HaveCount(expectedMangas.Count);
            foreach (var expectedManga in expectedMangas)
            {
                returnedMangas.Should().Contain(m => m.MangaId == expectedManga.MangaId);
                returnedMangas.First(m => m.MangaId == expectedManga.MangaId).MangaSeries
                    .Should().Contain(s => s.SeriesId == series.SeriesId);
            }

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetBySeriesAsync(series.SeriesId, false), Times.Once);
        }

        [Fact]
        public async Task GetPaged_ShouldReturnOkResult_WithPagedMangas()
        {
            // Arrange
            int pageNumber = 1;
            int pageSize = 10;
            var mangas = new List<Manga>();
            for (int i = 0; i < 15; i++)
            {
                mangas.Add(_dataGenerator.GenerateCompleteManga(i + 1));
            }
            var expectedMangas = mangas.Take(pageSize).Select(m => m.ToDto()).ToList();
            var totalCount = mangas.Count;

            _mockRepository.Setup(repo => repo.GetPagedAsync(pageNumber, pageSize, false))
                .ReturnsAsync((expectedMangas, totalCount));

            // Act
            var result = await _controller.GetPaged(pageNumber, pageSize);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var pagedResult = okResult.Value.Should().BeAssignableTo<PagedResult<MangaDTO>>().Subject;

            pagedResult.Items.Should().HaveCount(expectedMangas.Count);
            pagedResult.TotalCount.Should().Be(totalCount);
            pagedResult.PageNumber.Should().Be(pageNumber);
            pagedResult.PageSize.Should().Be(pageSize);
            pagedResult.TotalPages.Should().Be((int)Math.Ceiling(totalCount / (double)pageSize));

            foreach (var expectedManga in expectedMangas)
            {
                pagedResult.Items.Should().Contain(m => m.MangaId == expectedManga.MangaId);
            }

            // Verify repository was called
            _mockRepository.Verify(repo => repo.GetPagedAsync(pageNumber, pageSize, false), Times.Once);
        }

        [Fact]
        public async Task GetPaged_ShouldReturnBadRequest_WhenPageNumberIsInvalid()
        {
            // Arrange
            int pageNumber = 0;
            int pageSize = 10;

            // Act
            var result = await _controller.GetPaged(pageNumber, pageSize);

            // Assert
            result.Result.Should().BeOfType<BadRequestObjectResult>();

            // Verify repository was not called
            _mockRepository.Verify(repo => repo.GetPagedAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task GetPaged_ShouldReturnBadRequest_WhenPageSizeIsInvalid()
        {
            // Arrange
            int pageNumber = 1;
            int pageSize = 0;

            // Act
            var result = await _controller.GetPaged(pageNumber, pageSize);

            // Assert
            result.Result.Should().BeOfType<BadRequestObjectResult>();

            // Verify repository was not called
            _mockRepository.Verify(repo => repo.GetPagedAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task Search_ShouldReturnOkResult_WithMatchingMangas()
        {
            // Arrange
            string searchTerm = "Test Search Term";
            int pageNumber = 1;
            int pageSize = 20;
            var mangas = new List<Manga>();
            for (int i = 0; i < 3; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga(i + 1);
                manga.Title = $"{searchTerm} Manga {i + 1}";
                mangas.Add(manga);
            }

            var expectedMangas = mangas.Select(m => m.ToDto()).ToList();

            _mockRepository.Setup(repo => repo.SearchAsync(searchTerm, pageNumber, pageSize, false))
                .ReturnsAsync(expectedMangas);

            // Act
            var result = await _controller.Search(searchTerm);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var returnedMangas = okResult.Value.Should().BeAssignableTo<IEnumerable<MangaDTO>>().Subject;
            returnedMangas.Should().HaveCount(expectedMangas.Count);

            foreach (var expectedManga in expectedMangas)
            {
                returnedMangas.Should().Contain(m => m.MangaId == expectedManga.MangaId);
                returnedMangas.Should().Contain(m => m.Title.Contains(searchTerm));
            }

            // Verify repository was called
            _mockRepository.Verify(repo => repo.SearchAsync(searchTerm, pageNumber, pageSize, false), Times.Once);
        }

        [Fact]
        public async Task Search_ShouldReturnBadRequest_WhenTermIsEmpty()
        {
            // Arrange
            string searchTerm = "";

            // Act
            var result = await _controller.Search(searchTerm);

            // Assert
            result.Result.Should().BeOfType<BadRequestObjectResult>();

            // Verify repository was not called
            _mockRepository.Verify(repo => repo.SearchAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task Search_ShouldAllowMaxLengthTerm_AndCallRepository()
        {
            // Arrange
            string searchTerm = new string('a', 500);
            var expectedMangas = new List<MangaDTO>();

            _mockRepository.Setup(repo => repo.SearchAsync(searchTerm, 1, 20, false))
                .ReturnsAsync(expectedMangas);

            // Act
            var result = await _controller.Search(searchTerm);

            // Assert
            result.Result.Should().BeOfType<OkObjectResult>();
            _mockRepository.Verify(repo => repo.SearchAsync(searchTerm, 1, 20, false), Times.Once);
        }

        [Fact]
        public async Task Search_ShouldReturnBadRequest_WhenTermExceedsMaxLength()
        {
            // Arrange
            string searchTerm = new string('a', 501);

            // Act
            var result = await _controller.Search(searchTerm);

            // Assert
            result.Result.Should().BeOfType<BadRequestObjectResult>();

            // Verify repository was not called
            _mockRepository.Verify(repo => repo.SearchAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task GetByFileHash_ShouldReturnOkResult_WithMatchingMangas()
        {
            // Arrange
            string fileHash = "test-file-hash-123456";
            var mangas = new List<Manga>();
            for (int i = 0; i < 2; i++)
            {
                mangas.Add(_dataGenerator.GenerateCompleteManga(i + 1, fileHash: fileHash));
            }
            var expectedMangas = mangas.Select(m => m.ToDto()).ToList();

            _mockRepository.Setup(repo => repo.SearchByFileHashAsync(fileHash))
                .ReturnsAsync(expectedMangas);

            // Act
            var result = await _controller.GetByFileHashAsync(fileHash);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var returnedMangas = okResult.Value.Should().BeAssignableTo<IEnumerable<MangaDTO>>().Subject;
            returnedMangas.Should().HaveCount(expectedMangas.Count);

            foreach (var manga in returnedMangas)
            {
                manga.FileHash.Should().Be(fileHash);
            }

            // Verify repository was called
            _mockRepository.Verify(repo => repo.SearchByFileHashAsync(fileHash), Times.Once);
        }

        [Fact]
        public async Task GetByFileHash_ShouldReturnBadRequest_WhenHashIsEmpty()
        {
            // Arrange
            string fileHash = "";

            // Act
            var result = await _controller.GetByFileHashAsync(fileHash);

            // Assert
            result.Result.Should().BeOfType<BadRequestObjectResult>();

            // Verify repository was not called
            _mockRepository.Verify(repo => repo.SearchByFileHashAsync(It.IsAny<string>()), Times.Never);
        }

        #region AdvancedSearch Tests

        [Fact]
        public async Task AdvancedSearch_ShouldReturnOkResult_WithFilteredResults()
        {
            // Arrange
            var request = new AdvancedSearchRequest
            {
                Term = "Test",
                TagIds = new List<int> { 1, 2 },
                PageNumber = 1,
                PageSize = 10
            };

            var mangas = new List<Manga>();
            for (int i = 0; i < 3; i++)
            {
                mangas.Add(_dataGenerator.GenerateCompleteManga(i + 1));
            }
            var expectedMangas = mangas.Select(m => m.ToDto()).ToList();
            int totalCount = 3;

            _mockRepository.Setup(repo => repo.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync((expectedMangas, totalCount));

            // Act
            var result = await _controller.AdvancedSearchAsync(request);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var pagedResult = okResult.Value.Should().BeAssignableTo<PagedResult<MangaDTO>>().Subject;
            pagedResult.Items.Should().HaveCount(3);
            pagedResult.TotalCount.Should().Be(3);
            pagedResult.PageNumber.Should().Be(1);
            pagedResult.PageSize.Should().Be(10);

            // Verify repository was called
            _mockRepository.Verify(repo => repo.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()), Times.Once);
        }

        [Fact]
        public async Task AdvancedSearch_ShouldReturnOkResult_WhenRequestIsNull()
        {
            // Arrange
            var expectedMangas = new List<MangaDTO>();
            _mockRepository.Setup(repo => repo.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync((expectedMangas, 0));

            // Act
            var result = await _controller.AdvancedSearchAsync(null!);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var pagedResult = okResult.Value.Should().BeAssignableTo<PagedResult<MangaDTO>>().Subject;
            pagedResult.Items.Should().BeEmpty();
            pagedResult.TotalCount.Should().Be(0);

            // Verify repository was called with a default request
            _mockRepository.Verify(repo => repo.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()), Times.Once);
        }

        [Fact]
        public async Task AdvancedSearch_ShouldNormalizeInvalidPageParameters()
        {
            // Arrange
            var request = new AdvancedSearchRequest
            {
                PageNumber = -5,  // Invalid: should be normalized to 1
                PageSize = 500    // Invalid: should be clamped to 100
            };

            var expectedMangas = new List<MangaDTO>();
            _mockRepository.Setup(repo => repo.AdvancedSearchAsync(It.Is<AdvancedSearchRequest>(r =>
                r.PageNumber == 1 && r.PageSize == 100)))
                .ReturnsAsync((expectedMangas, 0));

            // Act
            var result = await _controller.AdvancedSearchAsync(request);

            // Assert
            var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var pagedResult = okResult.Value.Should().BeAssignableTo<PagedResult<MangaDTO>>().Subject;
            pagedResult.PageNumber.Should().Be(1);
            pagedResult.PageSize.Should().Be(100);
        }

        [Fact]
        public async Task AdvancedSearch_ShouldCallRepository_WithCorrectFiltersAsync()
        {
            // Arrange
            var request = new AdvancedSearchRequest
            {
                Term = "SearchTerm",
                TagIds = new List<int> { 1, 2, 3 },
                AuthorIds = new List<int> { 10 },
                ArtistIds = new List<int> { 20 },
                Language = "English",
                SortBy = "rating",
                Descending = true,
                PageNumber = 2,
                PageSize = 25
            };

            AdvancedSearchRequest? capturedRequest = null;
            _mockRepository.Setup(repo => repo.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .Callback<AdvancedSearchRequest>(r => capturedRequest = r)
                .ReturnsAsync((new List<MangaDTO>(), 0));

            // Act
            await _controller.AdvancedSearchAsync(request);

            // Assert
            capturedRequest.Should().NotBeNull();
            capturedRequest!.Term.Should().Be("SearchTerm");
            capturedRequest.TagIds.Should().BeEquivalentTo([1, 2, 3]);
            capturedRequest.AuthorIds.Should().BeEquivalentTo([10]);
            capturedRequest.ArtistIds.Should().BeEquivalentTo([20]);
            capturedRequest.Language.Should().Be("English");
            capturedRequest.SortBy.Should().Be("rating");
            capturedRequest.Descending.Should().BeTrue();
            capturedRequest.PageNumber.Should().Be(2);
            capturedRequest.PageSize.Should().Be(25);
        }

        #endregion

        [Fact]
        public async Task Download_ShouldReturnFile_WhenMangaAndFileExist()
        {
            // Arrange
            var tempFilePath = System.IO.Path.GetTempFileName();
            try
            {
                System.IO.File.WriteAllText(tempFilePath, "dummy content");
                var manga = _dataGenerator.GenerateCompleteManga(1);
                manga.FilePath = tempFilePath;
                var mangaDto = manga.ToDto();

                _mockRepository.Setup(repo => repo.GetByIdAsync(1, false))
                    .ReturnsAsync(mangaDto);

                // Act
                var result = await _controller.Download(1);

                // Assert
                var fileResult = result.Should().BeOfType<FileStreamResult>().Subject;
                fileResult.ContentType.Should().NotBeNullOrEmpty();
                fileResult.FileDownloadName.Should().Be(System.IO.Path.GetFileName(tempFilePath));

                // Dispose stream to release file lock
                fileResult.FileStream.Dispose();
            }
            finally
            {
                if (System.IO.File.Exists(tempFilePath))
                {
                    System.IO.File.Delete(tempFilePath);
                }
            }
        }

        [Fact]
        public async Task Download_ShouldReturnNotFound_WhenMangaFileDoesNotExist()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga(1);
            manga.FilePath = "non_existent_file.zip";
            var mangaDto = manga.ToDto();

            _mockRepository.Setup(repo => repo.GetByIdAsync(1, false))
                .ReturnsAsync(mangaDto);

            // Act
            var result = await _controller.Download(1);

            // Assert
            result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Fact]
        public async Task Download_ShouldReturnNotFound_WhenMangaDoesNotExist()
        {
            // Arrange
            _mockRepository.Setup(repo => repo.GetByIdAsync(999, false))
                .ReturnsAsync((MangaDTO?)null);

            // Act
            var result = await _controller.Download(999);

            // Assert
            result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Theory]
        [InlineData(".zip", "application/zip")]
        [InlineData(".cbz", "application/zip")]
        [InlineData(".rar", "application/x-rar-compressed")]
        [InlineData(".cbr", "application/x-rar-compressed")]
        [InlineData(".7z", "application/x-7z-compressed")]
        [InlineData(".unknown", "application/octet-stream")]
        public async Task Download_ShouldReturnCorrectContentType_ForFileExtension(string extension, string expectedContentType)
        {
            // Arrange
            var tempDir = System.IO.Path.GetTempPath();
            var tempFilePath = System.IO.Path.Combine(tempDir, $"test_manga{extension}");
            try
            {
                System.IO.File.WriteAllText(tempFilePath, "dummy content");
                var manga = _dataGenerator.GenerateCompleteManga(1);
                manga.FilePath = tempFilePath;
                var mangaDto = manga.ToDto();

                _mockRepository.Setup(repo => repo.GetByIdAsync(1, false))
                    .ReturnsAsync(mangaDto);

                // Act
                var result = await _controller.Download(1);

                // Assert
                var fileResult = result.Should().BeOfType<FileStreamResult>().Subject;
                fileResult.ContentType.Should().Be(expectedContentType);
                fileResult.FileDownloadName.Should().Be($"test_manga{extension}");

                // Dispose stream to release file lock
                fileResult.FileStream.Dispose();
            }
            finally
            {
                if (System.IO.File.Exists(tempFilePath))
                {
                    System.IO.File.Delete(tempFilePath);
                }
            }
        }

        [Fact]
        public async Task Download_ShouldReturnNotFound_WhenFilePathIsNull()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga(1);
            manga.FilePath = null;
            var mangaDto = manga.ToDto();

            _mockRepository.Setup(repo => repo.GetByIdAsync(1, false))
                .ReturnsAsync(mangaDto);

            // Act
            var result = await _controller.Download(1);

            // Assert
            result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Fact]
        public async Task Download_ShouldReturnNotFound_WhenFilePathIsEmpty()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga(1);
            manga.FilePath = "";
            var mangaDto = manga.ToDto();

            _mockRepository.Setup(repo => repo.GetByIdAsync(1, false))
                .ReturnsAsync(mangaDto);

            // Act
            var result = await _controller.Download(1);

            // Assert
            result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Fact]
        public async Task SearchMetadata_ShouldReturnEmptyResult_WhenNoProvidersReturnResults()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga(1).ToDto();
            _mockRepository.Setup(r => r.GetByIdAsync(1, false)).ReturnsAsync(manga);
            _mockMetadataService.Setup(s => s.SearchMangaAsync(It.IsAny<string>()))
                .ReturnsAsync(new List<MangaMetadataResult>());

            // Act
            var result = await _controller.SearchMetadata(1, "sample-query");

            // Assert
            var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var payload = ok.Value.Should().BeAssignableTo<IEnumerable<MangaMetadataResult>>().Subject;
            payload.Should().BeEmpty();
            _mockMetadataService.Verify(s => s.SearchMangaAsync(It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task SearchMetadata_ShouldReturnTooManyRequests_WhenProviderIsRateLimited()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga(1).ToDto();
            _mockRepository.Setup(r => r.GetByIdAsync(1, false)).ReturnsAsync(manga);
            _mockConfigService.Setup(s => s.GetValue("AniListApi.Enabled", false)).Returns(true);
            _mockMetadataService
                .Setup(s => s.SearchMangaAsync(It.IsAny<string>()))
                .ThrowsAsync(new HttpRequestException("rate limited", null, System.Net.HttpStatusCode.TooManyRequests));

            // Act
            var result = await _controller.SearchMetadata(1, "sample-query");

            // Assert
            var obj = result.Result.Should().BeOfType<ObjectResult>().Subject;
            obj.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        }

        #region GetPage Content-Type Detection

        private MangaController CreateControllerWithHttpContext()
        {
            var controller = new MangaController(
                _mockRepository.Object,
                _mockPageService.Object,
                _mockPublishEndpoint.Object,
                _mockPendingJobService.Object,
                _mockMetadataService.Object,
                _mockConfigService.Object,
                _mockLogger.Object);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            };
            return controller;
        }

        [Fact]
        public async Task GetPage_ShouldReturnPngContentType_ForPngImage()
        {
            // Arrange - PNG magic bytes: 89 50 4E 47
            var pngStream = new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
            _mockPageService.Setup(s => s.GetPageStreamAsync(1, 1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(pngStream);

            var controller = CreateControllerWithHttpContext();

            // Act
            var result = await controller.GetPage(1, 1);

            // Assert
            var fileResult = result.Should().BeOfType<FileStreamResult>().Subject;
            fileResult.ContentType.Should().Be("image/png");
        }

        [Fact]
        public async Task GetPage_ShouldReturnGifContentType_ForGifImage()
        {
            // Arrange - GIF magic bytes: 47 49 46
            var gifStream = new MemoryStream([0x47, 0x49, 0x46, 0x38, 0x39, 0x61]);
            _mockPageService.Setup(s => s.GetPageStreamAsync(1, 1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(gifStream);

            var controller = CreateControllerWithHttpContext();

            // Act
            var result = await controller.GetPage(1, 1);

            // Assert
            var fileResult = result.Should().BeOfType<FileStreamResult>().Subject;
            fileResult.ContentType.Should().Be("image/gif");
        }

        [Fact]
        public async Task GetPage_ShouldReturnWebpContentType_ForWebpImage()
        {
            // Arrange - RIFF magic bytes: 52 49 46 46
            var webpStream = new MemoryStream([0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00]);
            _mockPageService.Setup(s => s.GetPageStreamAsync(1, 1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(webpStream);

            var controller = CreateControllerWithHttpContext();

            // Act
            var result = await controller.GetPage(1, 1);

            // Assert
            var fileResult = result.Should().BeOfType<FileStreamResult>().Subject;
            fileResult.ContentType.Should().Be("image/webp");
        }

        [Fact]
        public async Task GetPage_ShouldReturnJpegContentType_ForJpegImage()
        {
            // Arrange - JPEG magic bytes: FF D8 FF
            var jpegStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10]);
            _mockPageService.Setup(s => s.GetPageStreamAsync(1, 1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(jpegStream);

            var controller = CreateControllerWithHttpContext();

            // Act
            var result = await controller.GetPage(1, 1);

            // Assert
            var fileResult = result.Should().BeOfType<FileStreamResult>().Subject;
            fileResult.ContentType.Should().Be("image/jpeg");
        }

        #endregion
    }
}
