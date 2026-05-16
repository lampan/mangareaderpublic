using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Controllers;
using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Test.Models;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    public class MangaControllerIntegrationTests : IntegrationTestBase
    {
        public MangaControllerIntegrationTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            // No need to create a new TestDataGenerator instance as it's available in the base class
        }

        protected override bool ResetDatabaseBeforeTest => false;

        protected override void ConfigureAppConfiguration(IConfigurationBuilder config)
        {
            base.ConfigureAppConfiguration(config);

            // Add JWT configuration
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT:Secret"] = "JWTAuthenticationSecuredMangaReaderV3SecretKeyForTesting",
                ["JWT:ValidIssuer"] = "http://localhost:5000",
                ["JWT:ValidAudience"] = "http://localhost:4200",
                ["JWT:TokenValidityInMinutes"] = "60",
                ["JWT:RefreshTokenValidityInDays"] = "7"
            });
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            base.ConfigureServices(services);

            // Set test environment flag
            services.Configure<AppSettings>(options =>
            {
                options.IsTestEnvironment = true;
                options.DisableAutoMigration = true;
                options.DisableAutoScan = true;
            });
        }

        #region Helper Methods

        /// <summary>
        /// Finds a tag that has a manga associated with it or creates the association if none exists
        /// </summary>
        private async Task<MangaTag> FindOrCreateTagWithMangaAsync()
        {
            using var scope = Factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Find a tag that has manga associated
            var tagWithManga = await dbContext.MangaTags
                .Include(mt => mt.Tag)
                .FirstOrDefaultAsync();

            // If no tag has manga, create the association
            if (tagWithManga == null)
            {
                var tag = await dbContext.Tags.FirstOrDefaultAsync();
                var manga = await dbContext.Mangas.FirstOrDefaultAsync();

                Assert.NotNull(tag);
                Assert.NotNull(manga);

                Output.WriteLine($"Creating manga-tag association between manga {manga.MangaId} and tag {tag.TagId}");

                // Create manga-tag association
                tagWithManga = new MangaTag
                {
                    MangaId = manga.MangaId,
                    TagId = tag.TagId
                };

                dbContext.MangaTags.Add(tagWithManga);
                await dbContext.SaveChangesAsync();

                // Reload with included Tag
                tagWithManga = await dbContext.MangaTags
                    .Include(mt => mt.Tag)
                    .FirstOrDefaultAsync(mt => mt.MangaId == manga.MangaId && mt.TagId == tag.TagId);
            }

            Assert.NotNull(tagWithManga);
            Assert.NotNull(tagWithManga.Tag);

            return tagWithManga;
        }

        /// <summary>
        /// Finds an author that has a manga associated with it or creates the association if none exists
        /// </summary>
        private async Task<MangaAuthor> FindOrCreateAuthorWithMangaAsync()
        {
            using var scope = Factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Find an author who has manga associated
            var authorWithManga = await dbContext.MangaAuthors
                .Include(ma => ma.Author)
                .FirstOrDefaultAsync();

            // If no author has manga, create the association
            if (authorWithManga == null)
            {
                var author = await dbContext.Authors.FirstOrDefaultAsync();
                var manga = await dbContext.Mangas.FirstOrDefaultAsync();

                Assert.NotNull(author);
                Assert.NotNull(manga);

                Output.WriteLine($"Creating manga-author association between manga {manga.MangaId} and author {author.AuthorId}");

                // Create manga-author association
                authorWithManga = new MangaAuthor
                {
                    MangaId = manga.MangaId,
                    AuthorId = author.AuthorId
                };

                dbContext.MangaAuthors.Add(authorWithManga);
                await dbContext.SaveChangesAsync();

                // Reload with included Author
                authorWithManga = await dbContext.MangaAuthors
                    .Include(ma => ma.Author)
                    .FirstOrDefaultAsync(ma => ma.MangaId == manga.MangaId && ma.AuthorId == author.AuthorId);
            }

            Assert.NotNull(authorWithManga);
            Assert.NotNull(authorWithManga.Author);

            return authorWithManga;
        }

        /// <summary>
        /// Finds a series that has a manga associated with it or creates the association if none exists
        /// </summary>
        private async Task<MangaSeries> FindOrCreateSeriesWithMangaAsync()
        {
            using var scope = Factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // Find a series that has manga associated
            var seriesWithManga = await dbContext.MangaSeries
                .Include(ms => ms.Series)
                .FirstOrDefaultAsync();

            // If no series has manga, create the association
            if (seriesWithManga == null)
            {
                var series = await dbContext.Series.FirstOrDefaultAsync();
                var manga = await dbContext.Mangas.FirstOrDefaultAsync();

                Assert.NotNull(series);
                Assert.NotNull(manga);

                Output.WriteLine($"Creating manga-series association between manga {manga.MangaId} and series {series.SeriesId}");

                // Create manga-series association
                seriesWithManga = new MangaSeries
                {
                    MangaId = manga.MangaId,
                    SeriesId = series.SeriesId
                };

                dbContext.MangaSeries.Add(seriesWithManga);
                await dbContext.SaveChangesAsync();

                // Reload with included Series
                seriesWithManga = await dbContext.MangaSeries
                    .Include(ms => ms.Series)
                    .FirstOrDefaultAsync(ms => ms.MangaId == manga.MangaId && ms.SeriesId == series.SeriesId);
            }

            Assert.NotNull(seriesWithManga);
            Assert.NotNull(seriesWithManga.Series);

            return seriesWithManga;
        }

        #endregion

        [Fact]
        public async Task GetAll_ShouldReturnAllMangas()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("api/Manga");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var mangas = await response.Content.ReadFromJsonAsync<List<MangaDTO>>();
            mangas.Should().NotBeNull();
            // We expect at least 3 mangas from the test data
            mangas!.Count.Should().BeGreaterThanOrEqualTo(3);
            // Check for titles instead of specific IDs
            mangas.Should().Contain(m => m.Title == "Awesome Manga Collection");
            mangas.Should().Contain(m => m.Title == "Manga Collection Vol.2");
            mangas.Should().Contain(m => m.Title == "Special Edition Manga");
        }

        [Fact]
        public async Task GetById_ShouldReturnManga_WhenMangaExists()
        {
            // Arrange
            Client.Should().NotBeNull();

            // First get all mangas to find the ID of the first one
            var allResponse = await Client!.GetAsync("api/Manga");
            var allMangas = await allResponse.Content.ReadFromJsonAsync<List<MangaDTO>>();
            var firstManga = allMangas!.Find(m => m.Title == "Awesome Manga Collection");
            firstManga.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync($"api/Manga/{firstManga!.MangaId}?includeDetails=true");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var manga = await response.Content.ReadFromJsonAsync<MangaDTO>();
            manga.Should().NotBeNull();
            manga!.MangaId.Should().Be(firstManga.MangaId);
            manga.Title.Should().Be("Awesome Manga Collection");
            manga.FileHash.Should().Be("hash-manga-1");
            manga.MangaAuthors.Should().HaveCountGreaterThanOrEqualTo(1);
            manga.MangaSeries.Should().HaveCount(1);
        }

        [Fact]
        public async Task GetById_ShouldReturnNotFound_WhenMangaDoesNotExist()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("api/Manga/999999");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Fact]
        public async Task GetByTag_ShouldReturnMangasWithTag()
        {
            // Arrange
            Assert.NotNull(Client);

            // Get a tag that has manga associated
            var tagWithManga = await FindOrCreateTagWithMangaAsync();

            // Act - Use a tag ID that definitely exists and has manga
            var response = await Client!.GetAsync($"api/Manga/tag/{tagWithManga.TagId}?includeDetails=true");
            response.EnsureSuccessStatusCode();

            var mangaWithTags = await response.Content.ReadFromJsonAsync<IEnumerable<MangaDTO>>();

            // Assert
            Assert.NotNull(mangaWithTags);
            Assert.True(mangaWithTags!.Any());

            // Log for diagnostics
            Output.WriteLine($"Found {mangaWithTags.Count()} manga with tag {tagWithManga.Tag.TagName}");
        }

        [Fact]
        public async Task GetByAuthor_ShouldReturnMangasWithAuthor()
        {
            // Arrange
            Assert.NotNull(Client);

            // Get an author that has manga associated
            var authorWithManga = await FindOrCreateAuthorWithMangaAsync();

            // Act - Use an author ID that definitely exists and has manga
            var response = await Client!.GetAsync($"api/Manga/author/{authorWithManga.AuthorId}?includeDetails=true");
            response.EnsureSuccessStatusCode();

            var mangaWithAuthors = await response.Content.ReadFromJsonAsync<IEnumerable<MangaDTO>>();

            // Assert
            Assert.NotNull(mangaWithAuthors);
            Assert.True(mangaWithAuthors!.Any());

            // Log for diagnostics
            Output.WriteLine($"Found {mangaWithAuthors.Count()} manga with author {authorWithManga.Author.Name}");
        }

        [Fact]
        public async Task GetBySeries_ShouldReturnMangasInSeries()
        {
            // Arrange
            Assert.NotNull(Client);

            // Get a series that has manga associated
            var seriesWithManga = await FindOrCreateSeriesWithMangaAsync();

            // Act - Use a series ID that definitely exists and has manga
            var response = await Client!.GetAsync($"api/Manga/series/{seriesWithManga.SeriesId}?includeDetails=true");
            response.EnsureSuccessStatusCode();

            var mangasInSeries = await response.Content.ReadFromJsonAsync<IEnumerable<MangaDTO>>();

            // Assert
            Assert.NotNull(mangasInSeries);
            Assert.True(mangasInSeries!.Any());

            // Log for diagnostics
            Output.WriteLine($"Found {mangasInSeries.Count()} manga in series {seriesWithManga.Series.Name}");
        }

        [Fact]
        public async Task GetPaged_ShouldReturnPagedMangas()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("/api/Manga/paged?pageNumber=1&pageSize=2");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var result = await response.Content.ReadFromJsonAsync<PagedResult<MangaDTO>>();
            result.Should().NotBeNull();
            result!.Items.Should().NotBeNull();
            result.Items.Count.Should().Be(2); // We requested 2 items per page
            result.TotalCount.Should().BeGreaterThanOrEqualTo(3); // Total should be at least 3 mangas
            result.PageNumber.Should().Be(1);
            result.PageSize.Should().Be(2);
            result.TotalPages.Should().BeGreaterThanOrEqualTo(2); // At least 2 pages
        }

        [Fact]
        public async Task Search_ShouldReturnMatchingMangas()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("/api/Manga/search?term=Manga");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.EnsureSuccessStatusCode(); // This will throw if the status code is not a success code

            var mangas = await response.Content.ReadFromJsonAsync<List<MangaDTO>>();
            mangas.Should().NotBeNull();
            mangas!.Count.Should().BeGreaterThan(0);
            // Check that we have at least one manga with "Manga" in the title
            mangas.Should().Contain(m => m.Title.Contains("Manga"));
        }

        [Fact]
        public async Task GetByFileHash_ShouldReturnMangaWithMatchingHash()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("/api/Manga/hash/hash-manga-3");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var mangas = await response.Content.ReadFromJsonAsync<List<MangaDTO>>();
            mangas.Should().NotBeNull();
            mangas!.Count.Should().Be(1);
            mangas[0].Title.Should().Be("Special Edition Manga");
            mangas[0].FileHash.Should().Be("hash-manga-3");
        }

        [Fact]
        public async Task GetById_WithoutIncludeDetails_ShouldNotIncludeRelatedEntities()
        {
            // Arrange
            Client.Should().NotBeNull();

            // First get all mangas to find the ID of the first one
            var allResponse = await Client!.GetAsync("api/Manga");
            var allMangas = await allResponse.Content.ReadFromJsonAsync<List<MangaDTO>>();
            var firstManga = allMangas!.Find(m => m.Title == "Awesome Manga Collection");
            firstManga.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync($"api/Manga/{firstManga!.MangaId}?includeDetails=false");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var manga = await response.Content.ReadFromJsonAsync<MangaDTO>();
            manga.Should().NotBeNull();
            manga!.MangaId.Should().Be(firstManga.MangaId);
            manga.Title.Should().Be("Awesome Manga Collection");
            // Related entities should be null when includeDetails=false
            manga.MangaAuthors.Should().BeEmpty();
            manga.MangaSeries.Should().BeEmpty();
        }

        [Fact]
        public async Task GetPaged_WithPageSizeExceedingLimit_ShouldReturnBadRequest()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("/api/Manga/paged?pageNumber=1&pageSize=1001");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task GetPaged_WithPageNumberBelowOne_ShouldReturnBadRequest()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("/api/Manga/paged?pageNumber=0&pageSize=10");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task Search_WithNoMatches_ShouldReturnEmptyList()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Act
            var response = await Client!.GetAsync("/api/Manga/search?term=NonExistentMangaTitle12345");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.EnsureSuccessStatusCode(); // This will throw if the status code is not a success code

            var mangas = await response.Content.ReadFromJsonAsync<List<MangaDTO>>();
            mangas.Should().NotBeNull();
            mangas!.Count.Should().Be(0);
        }

        [Fact]
        public async Task DiagnoseApiResponses()
        {
            // Arrange
            Assert.NotNull(Client);

            // Log the start of the test
            Output.WriteLine("Starting API diagnostics test");

            // Test basic manga endpoint with includeDetails=true
            var allMangaResponse = await Client.GetAsync("api/Manga?includeDetails=true");
            allMangaResponse.EnsureSuccessStatusCode();
            var allMangaContent = await allMangaResponse.Content.ReadAsStringAsync();
            var allManga = JsonSerializer.Deserialize<List<MangaDTO>>(allMangaContent, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            Output.WriteLine($"Retrieved {allManga?.Count ?? 0} manga from GET api/Manga?includeDetails=true");

            if (allManga != null && allManga.Count > 0)
            {
                var firstManga = allManga[0];
                Output.WriteLine($"First manga: {firstManga.MangaId} - {firstManga.Title}");
                Output.WriteLine($"First manga tags count: {firstManga.MangaTags?.Count ?? 0}");
                Output.WriteLine($"First manga authors count: {firstManga.MangaAuthors?.Count ?? 0}");
                Output.WriteLine($"First manga series count: {firstManga.MangaSeries?.Count ?? 0}");

                // Check manga details by ID
                var mangaDetailResponse = await Client.GetAsync($"api/Manga/{firstManga.MangaId}?includeDetails=true");
                mangaDetailResponse.EnsureSuccessStatusCode();
                var mangaDetailContent = await mangaDetailResponse.Content.ReadAsStringAsync();
                var mangaDetail = JsonSerializer.Deserialize<MangaDTO>(mangaDetailContent, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                Output.WriteLine($"Single manga details: {mangaDetail?.MangaId} - {mangaDetail?.Title}");
                Output.WriteLine($"Tags count: {mangaDetail?.MangaTags?.Count ?? 0}");
                Output.WriteLine($"Authors count: {mangaDetail?.MangaAuthors?.Count ?? 0}");
                Output.WriteLine($"Series count: {mangaDetail?.MangaSeries?.Count ?? 0}");

                // Test tag endpoint
                if (mangaDetail?.MangaTags != null && mangaDetail.MangaTags.Count > 0)
                {
                    var firstTag = mangaDetail.MangaTags[0];
                    var tagResponse = await Client.GetAsync($"api/Manga/tag/{firstTag.TagId}?includeDetails=true");
                    tagResponse.EnsureSuccessStatusCode();
                    var tagContent = await tagResponse.Content.ReadAsStringAsync();
                    var mangaByTag = JsonSerializer.Deserialize<List<MangaDTO>>(tagContent, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    Output.WriteLine($"Found {mangaByTag?.Count ?? 0} manga with tag {firstTag.TagName}");
                    if (mangaByTag != null && mangaByTag.Count > 0)
                    {
                        Output.WriteLine($"First manga by tag: {mangaByTag[0].MangaId} - {mangaByTag[0].Title}");
                        Output.WriteLine($"Tags count: {mangaByTag[0].MangaTags?.Count ?? 0}");
                    }
                }

                // Test author endpoint
                if (mangaDetail?.MangaAuthors != null && mangaDetail.MangaAuthors.Count > 0)
                {
                    var firstAuthor = mangaDetail.MangaAuthors[0];
                    // Use author ID instead of name
                    var authorResponse = await Client.GetAsync($"api/Manga/author/{firstAuthor.AuthorId}?includeDetails=true");
                    authorResponse.EnsureSuccessStatusCode();
                    var authorContent = await authorResponse.Content.ReadAsStringAsync();
                    var mangaByAuthor = JsonSerializer.Deserialize<List<MangaDTO>>(authorContent, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    Output.WriteLine($"Found {mangaByAuthor?.Count ?? 0} manga with author {firstAuthor.Name}");
                    if (mangaByAuthor != null && mangaByAuthor.Count > 0)
                    {
                        Output.WriteLine($"First manga by author: {mangaByAuthor[0].MangaId} - {mangaByAuthor[0].Title}");
                        Output.WriteLine($"Authors count: {mangaByAuthor[0].MangaAuthors?.Count ?? 0}");
                    }
                }
            }

            // Log database entity counts
            using (var scope = Factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var tagCount = await context.Tags.CountAsync();
                var authorCount = await context.Authors.CountAsync();
                var seriesCount = await context.Series.CountAsync();
                var mangaCount = await context.Mangas.CountAsync();
                var mangaTagCount = await context.MangaTags.CountAsync();
                var mangaAuthorCount = await context.MangaAuthors.CountAsync();
                var mangaSeriesCount = await context.MangaSeries.CountAsync();

                Output.WriteLine("\nDatabase entity counts:");
                Output.WriteLine($"Tags: {tagCount}");
                Output.WriteLine($"Authors: {authorCount}");
                Output.WriteLine($"Series: {seriesCount}");
                Output.WriteLine($"Mangas: {mangaCount}");
                Output.WriteLine($"MangaTags: {mangaTagCount}");
                Output.WriteLine($"MangaAuthors: {mangaAuthorCount}");
                Output.WriteLine($"MangaSeries: {mangaSeriesCount}");

                // Get a sample manga with all its relationships
                var sampleManga = await context.Mangas
                    .Include(m => m.MangaTags).ThenInclude(mt => mt.Tag)
                    .Include(m => m.MangaAuthors).ThenInclude(ma => ma.Author)
                    .Include(m => m.MangaSeries).ThenInclude(ms => ms.Series)
                    .FirstOrDefaultAsync();

                if (sampleManga != null)
                {
                    Output.WriteLine($"\nSample manga from DB: {sampleManga.MangaId} - {sampleManga.Title}");
                    Output.WriteLine($"Tags: {sampleManga.MangaTags?.Count ?? 0}");
                    Output.WriteLine($"Authors: {sampleManga.MangaAuthors?.Count ?? 0}");
                    Output.WriteLine($"Series: {sampleManga.MangaSeries?.Count ?? 0}");

                    if (sampleManga.MangaTags != null && sampleManga.MangaTags.Count > 0)
                    {
                        Output.WriteLine("Tag Names: " + string.Join(", ", sampleManga.MangaTags.Select(mt => mt.Tag?.TagName)));
                    }

                    if (sampleManga.MangaAuthors != null && sampleManga.MangaAuthors.Count > 0)
                    {
                        Output.WriteLine("Author Names: " + string.Join(", ", sampleManga.MangaAuthors.Select(ma => ma.Author?.Name)));
                    }

                    if (sampleManga.MangaSeries != null && sampleManga.MangaSeries.Count > 0)
                    {
                        Output.WriteLine("Series Names: " + string.Join(", ", sampleManga.MangaSeries.Select(ms => ms.Series?.Name)));
                    }
                }
            }

            // Test API for the manga we just found in the database
            using (var scope = Factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var sampleManga = await context.Mangas.FirstOrDefaultAsync();

                if (sampleManga != null)
                {
                    var apiResponse = await Client.GetAsync($"api/Manga/{sampleManga.MangaId}?includeDetails=true");
                    apiResponse.EnsureSuccessStatusCode();
                    var apiContent = await apiResponse.Content.ReadAsStringAsync();
                    var apiManga = JsonSerializer.Deserialize<MangaDTO>(apiContent, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    Output.WriteLine("\nAPI response for sample manga:");
                    Output.WriteLine($"ID: {apiManga?.MangaId}");
                    Output.WriteLine($"Title: {apiManga?.Title}");
                    Output.WriteLine($"Tags: {apiManga?.MangaTags?.Count ?? 0}");
                    Output.WriteLine($"Authors: {apiManga?.MangaAuthors?.Count ?? 0}");
                    Output.WriteLine($"Series: {apiManga?.MangaSeries?.Count ?? 0}");
                }
            }
        }

        [Fact]
        public async Task GetSampleData()
        {
            // Arrange
            Client.Should().NotBeNull();

            // Create a scope to get database context
            using (var scope = Factory!.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                // Check if there are any manga in the database
                var mangaCount = await dbContext.Mangas.CountAsync();
                Output.WriteLine($"Total manga in database: {mangaCount}");

                // Get the first manga with its relationships
                var manga = await dbContext.Mangas
                    .Include(m => m.MangaTags).ThenInclude(mt => mt.Tag)
                    .Include(m => m.MangaAuthors).ThenInclude(ma => ma.Author)
                    .Include(m => m.MangaSeries).ThenInclude(ms => ms.Series)
                    .Include(m => m.MangaEvents).ThenInclude(me => me.Event)
                    .Include(m => m.MangaGroups).ThenInclude(mg => mg.Group)
                    .Include(m => m.MangaMagazines).ThenInclude(mm => mm.Magazine)
                    .Include(m => m.MangaPages)
                    .FirstOrDefaultAsync();

                manga.Should().NotBeNull();

                // Log details about the manga and its relationships
                Output.WriteLine($"First manga: Id={manga!.MangaId}, Title='{manga.Title}'");
                Output.WriteLine($"  MangaTags: {(manga.MangaTags == null ? "NULL" : manga.MangaTags.Count.ToString())} items");
                if (manga.MangaTags != null && manga.MangaTags.Any())
                {
                    foreach (var tag in manga.MangaTags)
                    {
                        Output.WriteLine($"    - Tag: {tag.TagId}, Name: {tag.Tag?.TagName ?? "NULL"}");
                    }
                }

                Output.WriteLine($"  MangaAuthors: {(manga.MangaAuthors == null ? "NULL" : manga.MangaAuthors.Count.ToString())} items");
                if (manga.MangaAuthors != null && manga.MangaAuthors.Any())
                {
                    foreach (var author in manga.MangaAuthors)
                    {
                        Output.WriteLine($"    - Author: {author.AuthorId}, Name: {author.Author?.Name ?? "NULL"}");
                    }
                }

                Output.WriteLine($"  MangaSeries: {(manga.MangaSeries == null ? "NULL" : manga.MangaSeries.Count.ToString())} items");
                if (manga.MangaSeries != null && manga.MangaSeries.Any())
                {
                    foreach (var series in manga.MangaSeries)
                    {
                        Output.WriteLine($"    - Series: {series.SeriesId}, Name: {series.Series?.Name ?? "NULL"}");
                    }
                }

                // Check related tables counts
                var mangaTagsCount = await dbContext.MangaTags.CountAsync();
                var mangaAuthorsCount = await dbContext.MangaAuthors.CountAsync();
                var mangaSeriesCount = await dbContext.MangaSeries.CountAsync();

                Output.WriteLine($"Total manga tags in database: {mangaTagsCount}");
                Output.WriteLine($"Total manga authors in database: {mangaAuthorsCount}");
                Output.WriteLine($"Total manga series in database: {mangaSeriesCount}");

                // Test if the API works
                var response = await Client!.GetAsync($"api/Manga/{manga.MangaId}?includeDetails=true");
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                var dto = await response.Content.ReadFromJsonAsync<MangaDTO>();
                dto.Should().NotBeNull();
                Output.WriteLine($"API response for manga {manga.MangaId}: Title='{dto!.Title}'");
                Output.WriteLine($"  API MangaTags: {(dto.MangaTags == null ? "NULL" : dto.MangaTags.Count.ToString())} items");
                Output.WriteLine($"  API MangaAuthors: {(dto.MangaAuthors == null ? "NULL" : dto.MangaAuthors.Count.ToString())} items");
                Output.WriteLine($"  API MangaSeries: {(dto.MangaSeries == null ? "NULL" : dto.MangaSeries.Count.ToString())} items");
            }
        }
    }
}