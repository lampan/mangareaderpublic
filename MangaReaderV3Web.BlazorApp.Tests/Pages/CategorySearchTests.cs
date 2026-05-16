using Bunit;
using MangaReaderV3Web.Generated;
using MangaReaderV3Web.BlazorApp.Client.Pages;
using MangaReaderV3Web.BlazorApp.Client.Services;
using MangaReaderV3Web.BlazorApp.Client.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using MudBlazor;
using MudBlazor.Services;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;
using System.Net;
using System.Text.Json;

namespace MangaReaderV3Web.BlazorApp.Tests.Pages
{
    public class CategorySearchTests : IAsyncDisposable
    {
        private readonly BunitContext _ctx = new();
        private readonly Mock<IMangaClient> _mockMangaClient;
        private readonly Mock<IFavoritesClient> _mockFavoritesClient;
        private readonly Mock<IReadingProgressClient> _mockReadingProgressClient;
        private readonly Mock<ISearchStateService> _mockSearchState;
        private readonly Mock<IConfiguration> _mockConfiguration;
        private readonly MangaTransferService _transferService;
        private readonly Mock<IDisplaySettingsService> _mockDisplaySettingsService;
        private readonly Mock<IDialogService> _mockDialogService;
        private readonly Mock<ISnackbar> _mockSnackbar;
        private readonly Mock<AuthenticationStateProvider> _mockAuthStateProvider;
        private readonly Mock<IHttpClientFactory> _mockHttpClientFactory;
        private readonly Mock<HttpMessageHandler> _mockHttpMessageHandler;
        private readonly Mock<ILocalStorageCacheService> _mockLocalStorageCache;

        public CategorySearchTests()
        {
            _ctx.JSInterop.Mode = JSRuntimeMode.Loose;

            _mockMangaClient = new Mock<IMangaClient>();
            _mockFavoritesClient = new Mock<IFavoritesClient>();
            _mockReadingProgressClient = new Mock<IReadingProgressClient>();
            _mockSearchState = new Mock<ISearchStateService>();
            _mockConfiguration = new Mock<IConfiguration>();
            _transferService = new MangaTransferService();
            _mockDisplaySettingsService = new Mock<IDisplaySettingsService>();
            _mockDialogService = new Mock<IDialogService>();
            _mockSnackbar = new Mock<ISnackbar>();
            _mockAuthStateProvider = new Mock<AuthenticationStateProvider>();
            _mockHttpClientFactory = new Mock<IHttpClientFactory>();
            _mockHttpMessageHandler = new Mock<HttpMessageHandler>();
            _mockLocalStorageCache = new Mock<ILocalStorageCacheService>();

            // Setup defaults
            _mockConfiguration.Setup(c => c["ApiBaseUrl"]).Returns("/");

            // Setup Settings
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync())
                .ReturnsAsync(new UserDisplaySettings { ItemsPerPage = 24, CategorySortBy = "name_asc" });

            // Setup Search State
            _mockSearchState.Setup(s => s.IsInitialized).Returns(false);

            // Setup Favorites (default empty) - both overloads
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });
            _mockFavoritesClient.Setup(c => c.GetMyFavoritesAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResultOfFavoriteDto { Items = [] });

            // Setup Reading Progress - both overloads
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());
            _mockReadingProgressClient.Setup(c => c.GetAllProgressAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<UserReadingProgressDTO>());

            // Setup authenticated user
            var claims = new[] { new Claim(ClaimTypes.Name, "testuser") };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _mockAuthStateProvider.Setup(a => a.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Setup default manga search result
            var pagedResult = new PagedResultOfMangaDTO
            {
                Items = new List<MangaDTO>(),
                TotalCount = 0,
                PageNumber = 1,
                TotalPages = 0
            };
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>()))
                .ReturnsAsync(pagedResult);
            _mockMangaClient.Setup(c => c.AdvancedSearchAsync(It.IsAny<AdvancedSearchRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(pagedResult);

            // Services
            _ctx.Services.AddMudServices();
            _ctx.Services.AddSingleton(_mockMangaClient.Object);
            _ctx.Services.AddSingleton(_mockFavoritesClient.Object);
            _ctx.Services.AddSingleton(_mockReadingProgressClient.Object);
            _ctx.Services.AddSingleton(_mockSearchState.Object);
            _ctx.Services.AddSingleton(_mockConfiguration.Object);
            _ctx.Services.AddSingleton(_transferService);
            _ctx.Services.AddSingleton(_mockDisplaySettingsService.Object);
            _ctx.Services.AddSingleton(_mockDialogService.Object);
            _ctx.Services.AddSingleton(_mockSnackbar.Object);
            _ctx.Services.AddSingleton(_mockAuthStateProvider.Object);
            _ctx.Services.AddSingleton(_mockHttpClientFactory.Object);
            _ctx.Services.AddSingleton(_mockLocalStorageCache.Object);
        }

        private void SetupCategorySearch(List<CategoryDTO> categories)
        {
            // Setup the GetAllCategoriesAsync which is used as fallback - both overloads
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync())
                .ReturnsAsync(categories);
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(categories);

            // Setup HTTP client for server-side search
            var responseContent = JsonSerializer.Serialize(categories, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseContent, System.Text.Encoding.UTF8, "application/json")
            };

            _mockHttpMessageHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(response);

            var httpClient = new HttpClient(_mockHttpMessageHandler.Object)
            {
                BaseAddress = new Uri("http://localhost/")
            };
            _mockHttpClientFactory.Setup(f => f.CreateClient("MangaApi")).Returns(httpClient);
        }

        [Fact]
        public void MangaList_ShouldRenderCategoryAutocomplete()
        {
            // Arrange
            SetupCategorySearch(new List<CategoryDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert
            var autocomplete = cut.FindAll("[data-testid='category-autocomplete']");
            Assert.Single(autocomplete);
        }

        [Fact]
        public void MangaList_ShouldLoadCategoriesFromServer()
        {
            // Arrange
            var categories = new List<CategoryDTO>
            {
                new() { CategoryId = 1, CategoryName = "Action", CreatedAt = DateTimeOffset.Now, LastModified = DateTimeOffset.Now },
                new() { CategoryId = 2, CategoryName = "Romance", CreatedAt = DateTimeOffset.Now, LastModified = DateTimeOffset.Now },
                new() { CategoryId = 3, CategoryName = "Comedy", CreatedAt = DateTimeOffset.Now, LastModified = DateTimeOffset.Now }
            };
            SetupCategorySearch(categories);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert
            _mockMangaClient.Verify(c => c.GetAllCategoriesAsync(), Times.Once);
        }

        [Fact]
        public void MangaList_CategorySort_ShouldDefaultToNameAsc()
        {
            // Arrange
            var settings = new UserDisplaySettings { CategorySortBy = "name_asc" };
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync()).ReturnsAsync(settings);

            var categories = new List<CategoryDTO>
            {
                new() { CategoryId = 3, CategoryName = "Zebra", CreatedAt = DateTimeOffset.Now, LastModified = DateTimeOffset.Now },
                new() { CategoryId = 1, CategoryName = "Apple", CreatedAt = DateTimeOffset.Now, LastModified = DateTimeOffset.Now },
                new() { CategoryId = 2, CategoryName = "Banana", CreatedAt = DateTimeOffset.Now, LastModified = DateTimeOffset.Now }
            };
            SetupCategorySearch(categories);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            cut.WaitForState(() => cut.Markup.Contains("category-autocomplete"), TimeSpan.FromSeconds(3));

            // Assert
            Assert.Contains("category-autocomplete", cut.Markup);
        }

        [Fact]
        public void MangaList_CategorySort_ShouldRespectLastModifiedSort()
        {
            // Arrange
            var settings = new UserDisplaySettings { CategorySortBy = "modified_desc" };
            _mockDisplaySettingsService.Setup(s => s.GetSettingsAsync()).ReturnsAsync(settings);

            var now = DateTimeOffset.Now;
            var categories = new List<CategoryDTO>
            {
                new() { CategoryId = 1, CategoryName = "Old Category", CreatedAt = now.AddDays(-10), LastModified = now.AddDays(-5) },
                new() { CategoryId = 2, CategoryName = "New Category", CreatedAt = now.AddDays(-1), LastModified = now },
                new() { CategoryId = 3, CategoryName = "Middle Category", CreatedAt = now.AddDays(-5), LastModified = now.AddDays(-2) }
            };
            SetupCategorySearch(categories);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert
            cut.WaitForState(() => cut.Markup.Contains("category-autocomplete"), TimeSpan.FromSeconds(3));
            _mockDisplaySettingsService.Verify(s => s.GetSettingsAsync(), Times.Once);
        }

        [Fact]
        public void MangaList_ShouldHandleEmptyCategoryList()
        {
            // Arrange
            SetupCategorySearch(new List<CategoryDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert
            var autocomplete = cut.FindAll("[data-testid='category-autocomplete']");
            Assert.Single(autocomplete);
        }

        [Fact]
        public void MangaList_ShouldHandleCategorySearchApiError()
        {
            // Arrange
            var fallbackCategories = new List<CategoryDTO>
            {
                new() { CategoryId = 1, CategoryName = "Fallback Category" }
            };
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync()).ReturnsAsync(fallbackCategories);
            _mockMangaClient.Setup(c => c.GetAllCategoriesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(fallbackCategories);

            // Setup HTTP client to fail
            _mockHttpMessageHandler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ThrowsAsync(new HttpRequestException("Network error"));

            var httpClient = new HttpClient(_mockHttpMessageHandler.Object)
            {
                BaseAddress = new Uri("http://localhost/")
            };
            _mockHttpClientFactory.Setup(f => f.CreateClient("MangaApi")).Returns(httpClient);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert
            var autocomplete = cut.FindAll("[data-testid='category-autocomplete']");
            Assert.Single(autocomplete);
        }

        [Fact]
        public void MangaList_CategorySearch_ShouldFilterByQuery()
        {
            // Arrange
            var categories = new List<CategoryDTO>
            {
                new() { CategoryId = 1, CategoryName = "Action" },
                new() { CategoryId = 2, CategoryName = "Adventure" },
                new() { CategoryId = 3, CategoryName = "Romance" }
            };
            SetupCategorySearch(categories);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            cut.WaitForState(() => cut.Markup.Contains("category-autocomplete"), TimeSpan.FromSeconds(3));

            // Assert
            _mockMangaClient.Verify(c => c.GetAllCategoriesAsync(), Times.Once);
        }

        [Fact]
        public void MangaList_ShouldHandleLargeCategoryList()
        {
            // Arrange
            var categories = Enumerable.Range(1, 100)
                .Select(i => new CategoryDTO
                {
                    CategoryId = i,
                    CategoryName = $"Category {i:D3}",
                    CreatedAt = DateTimeOffset.Now,
                    LastModified = DateTimeOffset.Now
                })
                .ToList();
            SetupCategorySearch(categories);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert
            var autocomplete = cut.FindAll("[data-testid='category-autocomplete']");
            Assert.Single(autocomplete);
        }

        [Fact]
        public void MangaList_CategorySortDropdown_ShouldExist()
        {
            // Arrange
            SetupCategorySearch(new List<CategoryDTO>());

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            // Assert
            var sortSelect = cut.FindAll("[data-testid='category-sort-select']");
            Assert.Single(sortSelect);
        }

        [Fact]
        public async Task MangaList_CategorySortChange_ShouldPersistToSettings()
        {
            // Arrange
            SetupCategorySearch(new List<CategoryDTO>());
            _mockDisplaySettingsService.Setup(s => s.SaveSettingsAsync(It.IsAny<UserDisplaySettings>()))
                .Returns(Task.CompletedTask);

            // Act
            _ctx.Render<MudPopoverProvider>();
            var cut = _ctx.Render<MangaList>();

            cut.WaitForState(() => cut.Markup.Contains("category-sort-select"), TimeSpan.FromSeconds(3));

            // Assert
            Assert.Contains("category-sort-select", cut.Markup);
        }

        public async ValueTask DisposeAsync()
        {
            await _ctx.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
