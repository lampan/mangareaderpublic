using AngleSharp;
using AngleSharp.Dom;
using MangaReaderV3Web.Htmx.Models;
using MangaReaderV3Web.Htmx.Tests.Helpers;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

public class MangaListPageTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public MangaListPageTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static async Task<IDocument> ParseHtml(HttpResponseMessage response)
    {
        var html = await response.Content.ReadAsStringAsync();
        var context = BrowsingContext.New(Configuration.Default);
        return await context.OpenAsync(req => req.Content(html));
    }

    // --- Basic page rendering ---

    [Fact]
    public async Task MangaIndex_Returns200()
    {
        var response = await _client.GetAsync("/Manga");

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task MangaIndex_ContainsHtmxSwapTarget()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var target = doc.QuerySelector("#manga-list-content");
        Assert.NotNull(target);
    }

    [Fact]
    public async Task MangaIndex_RendersFullHtmlForNormalRequest()
    {
        var response = await _client.GetAsync("/Manga");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("<!DOCTYPE html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<html", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("</html>", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MangaIndex_DoesNotRenderFileSchemeThumbnailUrls()
    {
        var response = await _client.GetAsync("/Manga");
        var html = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("file:///Manga/", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("src=\"/Manga/thumbnail/", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MangaIndex_HtmxRequest_ReturnsPartialWithoutLayout()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/Manga");
        request.Headers.Add("HX-Request", "true");

        var response = await _client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        response.EnsureSuccessStatusCode();
        Assert.DoesNotContain("<!DOCTYPE html>", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<html", html, StringComparison.OrdinalIgnoreCase);
    }

    // --- Search input ---

    [Fact]
    public async Task SearchInput_HasCorrectHtmxAttributes()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var searchInput = doc.QuerySelector("input[name='search']");
        Assert.NotNull(searchInput);
        Assert.NotNull(searchInput.GetAttribute("hx-get"));
        Assert.Equal("#manga-results-content", searchInput.GetAttribute("hx-target"));
        Assert.Equal("#manga-results-content", searchInput.GetAttribute("hx-select"));
        Assert.Equal("true", searchInput.GetAttribute("hx-replace-url"));
        Assert.Contains("input changed delay:300ms", searchInput.GetAttribute("hx-trigger")!);
    }

    [Fact]
    public async Task SearchInput_HasHxIncludeForFormAndDisplaySettings()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var searchInput = doc.QuerySelector("input[name='search']");
        var hxInclude = searchInput!.GetAttribute("hx-include")!;
        Assert.Contains("#manga-filter-form", hxInclude);
        Assert.Contains("#display-settings-inputs", hxInclude);
    }

    [Fact]
    public async Task SearchInput_ResetsPageTo1()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var searchInput = doc.QuerySelector("input[name='search']");
        var hxVals = searchInput!.GetAttribute("hx-vals");
        Assert.NotNull(hxVals);
        Assert.Contains("\"pageNumber\"", hxVals);
        Assert.Contains("\"1\"", hxVals);
    }

    [Fact]
    public async Task SearchInput_HasPlaceholder()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var searchInput = doc.QuerySelector("input[name='search']");
        Assert.Contains("Search", searchInput!.GetAttribute("placeholder")!);
    }

    [Fact]
    public async Task SearchInput_DisablesBrowserAutocompleteFeatures()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var searchInput = doc.QuerySelector("input[name='search']");
        Assert.Equal("off", searchInput!.GetAttribute("autocomplete"));
        Assert.Equal("off", searchInput.GetAttribute("autocapitalize"));
        Assert.Equal("off", searchInput.GetAttribute("autocorrect"));
        Assert.Equal("false", searchInput.GetAttribute("spellcheck"));
    }

    [Fact]
    public async Task SearchInput_HasSearchIcon()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var searchIcon = doc.QuerySelectorAll(".material-icons")
            .FirstOrDefault(e => e.TextContent.Trim() == "search");
        Assert.NotNull(searchIcon);
    }

    // --- Sort dropdown ---

    [Fact]
    public async Task SortDropdown_Exists()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var sortSelect = doc.QuerySelector("select[name='sortBy']");
        Assert.NotNull(sortSelect);
    }

    [Fact]
    public async Task SortDropdown_HasAllOptions()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var sortSelect = doc.QuerySelector("select[name='sortBy']");
        var options = sortSelect!.QuerySelectorAll("option");
        var values = options.Select(o => o.GetAttribute("value")).ToList();

        Assert.Contains("dateAdded_desc", values);
        Assert.Contains("dateAdded_asc", values);
        Assert.Contains("title_asc", values);
        Assert.Contains("title_desc", values);
        Assert.Contains("rating_desc", values);
        Assert.Contains("rating_asc", values);
        Assert.Contains("lastViewed_desc", values);
        Assert.Contains("viewCount_desc", values);
        Assert.Contains("lastModified_desc", values);
        Assert.Contains("lastModified_asc", values);
    }

    [Fact]
    public async Task SortDropdown_HasCorrectHtmxAttributes()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var sortSelect = doc.QuerySelector("select[name='sortBy']");
        Assert.NotNull(sortSelect!.GetAttribute("hx-get"));
        Assert.Equal("change", sortSelect.GetAttribute("hx-trigger"));
        Assert.Equal("#manga-list-content", sortSelect.GetAttribute("hx-target"));
        Assert.Equal("true", sortSelect.GetAttribute("hx-push-url"));
        Assert.Contains("#manga-filter-form", sortSelect.GetAttribute("hx-include")!);
        Assert.Contains("#display-settings-inputs", sortSelect.GetAttribute("hx-include")!);
    }

    [Fact]
    public async Task SortDropdown_HasLabel()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var labels = doc.QuerySelectorAll(".label-text");
        var sortLabel = labels.FirstOrDefault(l => l.TextContent.Trim() == "Sort");
        Assert.NotNull(sortLabel);
    }

    // --- Category filter ---

    [Fact]
    public async Task CategoryFilter_HasSearchInput()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var catInput = doc.QuerySelector("#category-search-input");
        Assert.NotNull(catInput);
        Assert.Equal("Category", catInput.GetAttribute("placeholder"));
    }

    [Fact]
    public async Task CategoryFilter_HasHiddenCategoryIdInput()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var hiddenInput = doc.QuerySelector("#category-id-hidden");
        Assert.NotNull(hiddenInput);
        Assert.Equal("hidden", hiddenInput.GetAttribute("type"));
        Assert.Equal("categoryId", hiddenInput.GetAttribute("name"));
    }

    [Fact]
    public async Task CategoryFilter_HiddenInput_HasHtmxAttributes()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var hiddenInput = doc.QuerySelector("#category-id-hidden");
        Assert.NotNull(hiddenInput!.GetAttribute("hx-get"));
        Assert.Equal("change", hiddenInput.GetAttribute("hx-trigger"));
        Assert.Equal("#manga-list-content", hiddenInput.GetAttribute("hx-target"));
        Assert.Equal("true", hiddenInput.GetAttribute("hx-push-url"));
    }

    [Fact]
    public async Task CategoryFilter_HasDropdownWithCategories()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var dropdown = doc.QuerySelector("#category-dropdown");
        Assert.NotNull(dropdown);

        var options = dropdown.QuerySelectorAll(".category-option");
        Assert.True(options.Length > 0, "Should have category options");
    }

    [Fact]
    public async Task CategoryFilter_OptionsHaveDataAttributes()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var options = doc.QuerySelectorAll(".category-option");
        foreach (var option in options)
        {
            Assert.NotNull(option.GetAttribute("data-id"));
            Assert.NotNull(option.GetAttribute("data-name"));
        }
    }

    // --- Category sort dropdown ---

    [Fact]
    public async Task CatSortDropdown_Exists()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var catSort = doc.QuerySelector("select[name='catSort']");
        Assert.NotNull(catSort);
    }

    [Fact]
    public async Task CatSortDropdown_HasOptions()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var catSort = doc.QuerySelector("select[name='catSort']");
        var values = catSort!.QuerySelectorAll("option")
            .Select(o => o.GetAttribute("value")).ToList();

        Assert.Contains("name_asc", values);
        Assert.Contains("name_desc", values);
        Assert.Contains("modified_desc", values);
        Assert.Contains("created_desc", values);
    }

    [Fact]
    public async Task CatSortDropdown_HasHtmxAttributes()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var catSort = doc.QuerySelector("select[name='catSort']");
        Assert.NotNull(catSort!.GetAttribute("hx-get"));
        Assert.Equal("change", catSort.GetAttribute("hx-trigger"));
        Assert.Equal("#manga-list-content", catSort.GetAttribute("hx-target"));
    }

    [Fact]
    public async Task CatSortDropdown_HasLabel()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var labels = doc.QuerySelectorAll(".label-text");
        var label = labels.FirstOrDefault(l => l.TextContent.Contains("Cat."));
        Assert.NotNull(label);
    }

    [Fact]
    public async Task CatSort_NameAsc_OrdersCategoriesAscending()
    {
        _factory.MockHandler.CategoriesResult =
        [
            new CategoryDto { CategoryId = 1, CategoryName = "Gamma" },
            new CategoryDto { CategoryId = 2, CategoryName = "Alpha" },
            new CategoryDto { CategoryId = 3, CategoryName = "Beta" }
        ];

        var response = await _client.GetAsync("/Manga?catSort=name_asc");
        var doc = await ParseHtml(response);

        var optionNames = doc.QuerySelectorAll(".category-option")
            .Select(e => e.GetAttribute("data-name"))
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Take(3)
            .ToList();

        Assert.Equal(["Alpha", "Beta", "Gamma"], optionNames);
    }

    [Fact]
    public async Task CatSort_NameDesc_OrdersCategoriesDescending()
    {
        _factory.MockHandler.CategoriesResult =
        [
            new CategoryDto { CategoryId = 1, CategoryName = "Gamma" },
            new CategoryDto { CategoryId = 2, CategoryName = "Alpha" },
            new CategoryDto { CategoryId = 3, CategoryName = "Beta" }
        ];

        var response = await _client.GetAsync("/Manga?catSort=name_desc");
        var doc = await ParseHtml(response);

        var optionNames = doc.QuerySelectorAll(".category-option")
            .Select(e => e.GetAttribute("data-name"))
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Take(3)
            .ToList();

        Assert.Equal(["Gamma", "Beta", "Alpha"], optionNames);
    }

    [Fact]
    public async Task CatSort_ModifiedDesc_OrdersByLastModifiedDescending()
    {
        _factory.MockHandler.CategoriesResult =
        [
            new CategoryDto { CategoryId = 1, CategoryName = "Alpha", LastModified = new DateTimeOffset(2024, 01, 01, 0, 0, 0, TimeSpan.Zero) },
            new CategoryDto { CategoryId = 2, CategoryName = "Beta", LastModified = new DateTimeOffset(2024, 02, 01, 0, 0, 0, TimeSpan.Zero) },
            new CategoryDto { CategoryId = 3, CategoryName = "Gamma", LastModified = new DateTimeOffset(2024, 03, 01, 0, 0, 0, TimeSpan.Zero) }
        ];

        var response = await _client.GetAsync("/Manga?catSort=modified_desc");
        var doc = await ParseHtml(response);

        var optionNames = doc.QuerySelectorAll(".category-option")
            .Select(e => e.GetAttribute("data-name"))
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Take(3)
            .ToList();

        Assert.Equal(["Gamma", "Beta", "Alpha"], optionNames);
    }

    [Fact]
    public async Task CatSort_CreatedDesc_OrdersByCreatedAtDescending()
    {
        _factory.MockHandler.CategoriesResult =
        [
            new CategoryDto { CategoryId = 1, CategoryName = "Alpha", CreatedAt = new DateTimeOffset(2024, 01, 01, 0, 0, 0, TimeSpan.Zero) },
            new CategoryDto { CategoryId = 2, CategoryName = "Beta", CreatedAt = new DateTimeOffset(2024, 02, 01, 0, 0, 0, TimeSpan.Zero) },
            new CategoryDto { CategoryId = 3, CategoryName = "Gamma", CreatedAt = new DateTimeOffset(2024, 03, 01, 0, 0, 0, TimeSpan.Zero) }
        ];

        var response = await _client.GetAsync("/Manga?catSort=created_desc");
        var doc = await ParseHtml(response);

        var optionNames = doc.QuerySelectorAll(".category-option")
            .Select(e => e.GetAttribute("data-name"))
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Take(3)
            .ToList();

        Assert.Equal(["Gamma", "Beta", "Alpha"], optionNames);
    }

    // --- Help button + modal ---

    [Fact]
    public async Task SearchHelpButton_Exists()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var helpIcons = doc.QuerySelectorAll(".material-icons")
            .Where(e => e.TextContent.Trim() == "help_outline")
            .ToList();
        Assert.True(helpIcons.Count > 0, "Should have at least one help icon");
    }

    [Fact]
    public async Task SearchHelpModal_Exists()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var modal = doc.QuerySelector("#search-help-modal");
        Assert.NotNull(modal);
    }

    [Fact]
    public async Task SearchHelpModal_ContainsSearchSyntaxExamples()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var modal = doc.QuerySelector("#search-help-modal");
        var text = modal!.TextContent;
        Assert.Contains("artist:", text);
        Assert.Contains("female:", text);
        Assert.Contains("-tag", text);
        Assert.Contains("OR", text);
        Assert.Contains("Exact", text);
        Assert.Contains("Wildcards", text);
        Assert.Contains("pages:", text);
    }

    [Fact]
    public async Task SearchHelpModal_HasCloseButton()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var modal = doc.QuerySelector("#search-help-modal");
        var closeBtn = modal!.QuerySelectorAll("button")
            .FirstOrDefault(b => b.TextContent.Trim() == "Close");
        Assert.NotNull(closeBtn);
    }

    // --- Results count ---

    [Fact]
    public async Task ResultsCount_DisplayedWhenHasResults()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 5, totalCount: 50);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var text = doc.DocumentElement.TextContent;
        Assert.Contains("50", text); // "50 manga"
    }

    [Fact]
    public async Task ResultsCount_ShowsNoMangaFoundWhenEmpty()
    {
        _factory.MockHandler.SearchResult = TestData.CreateEmptyResult();

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var text = doc.DocumentElement.TextContent;
        Assert.Contains("No manga found", text);
    }

    // --- Manga cards ---

    [Fact]
    public async Task MangaCards_RenderedInGrid()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 5);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var cards = doc.QuerySelectorAll(".manga-card");
        Assert.Equal(5, cards.Length);
    }

    [Fact]
    public async Task MangaCard_ShowsTitle()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].Title = "Dragon Ball Z";

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var cardTitle = doc.QuerySelector(".manga-card .card-title");
        Assert.NotNull(cardTitle);
        Assert.Contains("Dragon Ball Z", cardTitle.TextContent);
    }

    [Fact]
    public async Task MangaCard_TitleNotTruncated()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].Title = "A Very Long Manga Title That Should Not Be Truncated";

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var cardTitle = doc.QuerySelector(".manga-card .card-title");
        Assert.NotNull(cardTitle);
        // Should NOT have line-clamp CSS classes
        Assert.DoesNotContain("line-clamp", cardTitle.ClassName ?? "");
        Assert.Contains("A Very Long Manga Title", cardTitle.TextContent);
    }

    [Fact]
    public async Task MangaCard_ShowsThumbnailWithCorrectUrl()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].MangaId = 42;

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var img = doc.QuerySelector(".manga-card img");
        Assert.NotNull(img);
        Assert.Equal("/api/Manga/thumbnail/42", img.GetAttribute("src"));
    }

    [Fact]
    public async Task MangaCard_ShowsTags_NotPageCount()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        var manga = _factory.MockHandler.SearchResult.Items[0];
        manga.MangaTags =
        [
            new() { TagId = 1, TagName = "Action" },
            new() { TagId = 2, TagName = "Adventure" },
            new() { TagId = 3, TagName = "Comedy" }
        ];
        manga.TotalPages = 100;

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var card = doc.QuerySelector(".manga-card");
        var text = card!.TextContent;
        Assert.Contains("Action", text);
        Assert.Contains("Adventure", text);
        Assert.Contains("Comedy", text);
        // Should NOT show page count on the card
        Assert.DoesNotContain("100 pages", text);
    }

    [Fact]
    public async Task MangaCard_ShowsFirst3Tags()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].MangaTags =
        [
            new() { TagId = 1, TagName = "Tag1" },
            new() { TagId = 2, TagName = "Tag2" },
            new() { TagId = 3, TagName = "Tag3" },
            new() { TagId = 4, TagName = "Tag4" },
            new() { TagId = 5, TagName = "Tag5" }
        ];

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var badges = doc.QuerySelectorAll(".manga-card .badge");
        var tagBadges = badges.Where(b =>
            b.TextContent.Trim().StartsWith("Tag", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, tagBadges.Count);
    }

    [Fact]
    public async Task MangaCard_ShowsPlusNMore_WhenMoreThan3Tags()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].MangaTags =
        [
            new() { TagId = 1, TagName = "Tag1" },
            new() { TagId = 2, TagName = "Tag2" },
            new() { TagId = 3, TagName = "Tag3" },
            new() { TagId = 4, TagName = "Tag4" },
            new() { TagId = 5, TagName = "Tag5" }
        ];

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var text = doc.QuerySelector(".manga-card")!.TextContent;
        Assert.Contains("+2 more", text);
    }

    [Fact]
    public async Task MangaCard_NoPlusMore_WhenExactly3Tags()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].MangaTags =
        [
            new() { TagId = 1, TagName = "Tag1" },
            new() { TagId = 2, TagName = "Tag2" },
            new() { TagId = 3, TagName = "Tag3" }
        ];

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var text = doc.QuerySelector(".manga-card")!.TextContent;
        Assert.DoesNotContain("more", text);
    }

    [Fact]
    public async Task MangaCard_ShowsCategoryBadge()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].Category = new()
        {
            CategoryId = 1,
            CategoryName = "Action"
        };

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var badge = doc.QuerySelector(".manga-card .badge-primary");
        Assert.NotNull(badge);
        Assert.Contains("Action", badge.TextContent);
    }

    [Fact]
    public async Task MangaCard_ShowsAuthorOnHover()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].MangaAuthors =
            [new() { AuthorId = 1, AuthorName = "Toriyama" }];

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var card = doc.QuerySelector(".manga-card");
        Assert.Contains("Toriyama", card!.TextContent);
    }

    [Fact]
    public async Task MangaCard_HasDetailsButton()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].MangaId = 42;

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var detailsLink = doc.QuerySelectorAll(".manga-card a")
            .FirstOrDefault(a => a.TextContent.Trim() == "Details");
        Assert.NotNull(detailsLink);
        Assert.Contains("/Manga/Detail/42", detailsLink.GetAttribute("href")!);
    }

    [Fact]
    public async Task MangaCard_ThumbnailLinksToReader()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);
        _factory.MockHandler.SearchResult.Items[0].MangaId = 42;

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var link = doc.QuerySelector(".manga-card .thumbnail-container a");
        Assert.NotNull(link);
        Assert.Contains("/Read/42/1", link.GetAttribute("href")!);
    }

    [Fact]
    public async Task MangaCard_HasLazyLoadingImages()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 1, totalCount: 1);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var img = doc.QuerySelector(".manga-card img");
        Assert.NotNull(img);
        Assert.Equal("lazy", img.GetAttribute("loading"));
    }

    // --- Empty state ---

    [Fact]
    public async Task EmptyState_ShowsMessage()
    {
        _factory.MockHandler.SearchResult = TestData.CreateEmptyResult();

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var text = doc.DocumentElement.TextContent;
        Assert.Contains("No manga found", text);
    }

    [Fact]
    public async Task EmptyState_ShowsLibraryBooksIcon()
    {
        _factory.MockHandler.SearchResult = TestData.CreateEmptyResult();

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var icon = doc.QuerySelectorAll(".material-icons")
            .FirstOrDefault(e => e.TextContent.Trim() == "library_books");
        Assert.NotNull(icon);
    }

    // --- Filter form ---

    [Fact]
    public async Task FilterForm_HasHiddenPageInput()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var hidden = doc.QuerySelector("#manga-filter-form input[name='pageNumber']");
        Assert.NotNull(hidden);
        Assert.Equal("hidden", hidden.GetAttribute("type"));
    }

    [Fact]
    public async Task FilterForm_DoesNotUseHiddenDescendingInput()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var hidden = doc.QuerySelector("#manga-filter-form input[name='descending']");
        Assert.Null(hidden);
    }

    [Fact]
    public async Task DisplaySettingsModal_HasPageSizeSelector()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var pageSize = doc.QuerySelector("#display-settings-inputs select[name='pageSize']");
        Assert.NotNull(pageSize);

        var values = pageSize.QuerySelectorAll("option")
            .Select(o => o.GetAttribute("value"))
            .ToList();
        Assert.Contains("12", values);
        Assert.Contains("24", values);
        Assert.Contains("48", values);
        Assert.Contains("96", values);
    }

    [Fact]
    public async Task DisplaySettingsModal_HasThumbnailScaleSlider()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var slider = doc.QuerySelector("#display-settings-inputs input[name='thumbScale']");
        Assert.NotNull(slider);
        Assert.Equal("range", slider.GetAttribute("type"));
        Assert.Equal("70", slider.GetAttribute("min"));
        Assert.Equal("140", slider.GetAttribute("max"));
    }

    [Fact]
    public async Task DisplaySettingsModal_HasGridGapSlider()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var slider = doc.QuerySelector("#display-settings-inputs input[name='gridGap']");
        Assert.NotNull(slider);
        Assert.Equal("range", slider.GetAttribute("type"));
        Assert.Equal("8", slider.GetAttribute("min"));
        Assert.Equal("32", slider.GetAttribute("max"));
    }

    [Fact]
    public async Task DisplaySettingsModal_HasCardWidthSlider()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var slider = doc.QuerySelector("#display-settings-inputs input[name='cardWidth']");
        Assert.NotNull(slider);
        Assert.Equal("range", slider.GetAttribute("type"));
        Assert.Equal("120", slider.GetAttribute("min"));
        Assert.Equal("400", slider.GetAttribute("max"));
    }

    [Fact]
    public async Task DisplaySettingsButton_Exists()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        // Display settings uses a DaisyUI dropdown trigger (div[role=button]), not a native button.
        var displayButton = doc.QuerySelectorAll("[role='button']").Concat(doc.QuerySelectorAll("button"))
            .FirstOrDefault(b => b.TextContent.Contains("Display", StringComparison.Ordinal));
        Assert.NotNull(displayButton);
    }

    // --- Responsive grid settings ---

    [Fact]
    public async Task Grid_HasSettingsStyleVariables()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 3);

        var response = await _client.GetAsync("/Manga?thumbScale=120&gridGap=22&cardWidth=210");
        var doc = await ParseHtml(response);

        var grid = doc.QuerySelector("#manga-grid .manga-grid");
        Assert.NotNull(grid);
        var style = grid.GetAttribute("style") ?? string.Empty;
        Assert.Contains("--thumb-scale:120", style);
        Assert.Contains("--grid-gap:22", style);
        Assert.Contains("--card-width:210", style);
    }

    // --- Display settings roundtrip (regression: settings must survive navigation) ---

    [Fact]
    public async Task DisplaySettingsModal_CardWidthSlider_ReflectsQueryParam()
    {
        // Regression: saveMangaListStateFromForm() was overwriting localStorage without
        // display settings because they live outside the form. The server must reflect
        // the param back so HTMX restore requests correctly repopulate the sliders.
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 3);
        var response = await _client.GetAsync("/Manga?cardWidth=250");
        var doc = await ParseHtml(response);

        var slider = doc.QuerySelector("#display-settings-inputs input[name='cardWidth']");
        Assert.Equal("250", slider?.GetAttribute("value"));
    }

    [Fact]
    public async Task DisplaySettingsModal_ThumbScaleSlider_ReflectsQueryParam()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 3);
        var response = await _client.GetAsync("/Manga?thumbScale=130");
        var doc = await ParseHtml(response);

        var slider = doc.QuerySelector("#display-settings-inputs input[name='thumbScale']");
        Assert.Equal("130", slider?.GetAttribute("value"));
    }

    [Fact]
    public async Task DisplaySettingsModal_GridGapSlider_ReflectsQueryParam()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 3);
        var response = await _client.GetAsync("/Manga?gridGap=20");
        var doc = await ParseHtml(response);

        var slider = doc.QuerySelector("#display-settings-inputs input[name='gridGap']");
        Assert.Equal("20", slider?.GetAttribute("value"));
    }

    [Fact]
    public async Task DisplaySettingsModal_PageSize_ReflectsQueryParam()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(itemCount: 3, pageSize: 48);
        var response = await _client.GetAsync("/Manga?pageSize=48");
        var doc = await ParseHtml(response);

        var selected = doc.QuerySelectorAll("#display-settings-inputs select[name='pageSize'] option")
            .FirstOrDefault(o => o.GetAttribute("value") == "48");
        Assert.NotNull(selected);
        Assert.NotNull(selected.GetAttribute("selected")); // server sets selected attribute
    }

    // --- Category JS functions ---

    [Fact]
    public async Task Page_ContainsCategoryJavaScript()
    {
        var response = await _client.GetAsync("/Manga");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("showCategoryDropdown", html);
        Assert.Contains("filterCategories", html);
        Assert.Contains("selectCategory", html);
        Assert.Contains("clearCategory", html);
    }

    // --- Browse categories icon ---

    [Fact]
    public async Task BrowseCategoriesIcon_Exists()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var icon = doc.QuerySelectorAll(".material-icons")
            .FirstOrDefault(e => e.TextContent.Trim() == "folder_open");
        Assert.NotNull(icon);
    }

    [Fact]
    public async Task SearchInput_HasSuggestionsContainer()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        Assert.NotNull(doc.QuerySelector("#search-suggestions-wrap"));
        Assert.NotNull(doc.QuerySelector("#search-suggestions"));
        Assert.NotNull(doc.QuerySelector("#manga-results-content"));
    }

    [Fact]
    public async Task SuggestionsHandler_ReturnsSuggestionMarkup()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/Manga?handler=Suggestions&query=artist");
        request.Headers.Add("HX-Request", "true");

        var response = await _client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        response.EnsureSuccessStatusCode();
        Assert.Contains("artist:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SuggestionsHandler_ReturnsSuggestionMarkup_ForSearchParamFallback()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/Manga?handler=Suggestions&search=artist");
        request.Headers.Add("HX-Request", "true");

        var response = await _client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        response.EnsureSuccessStatusCode();
        Assert.Contains("artist:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SuggestionsContainer_UsesHxValsToSendQueryFromInput()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var suggestions = doc.QuerySelector("#search-suggestions");
        var hxVals = suggestions?.GetAttribute("hx-vals") ?? string.Empty;
        Assert.Contains("query", hxVals, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("manga-search-input", hxVals, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SuggestionsContainer_HasSuggestRefreshTriggerForPostSwapRefetch()
    {
        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var suggestions = doc.QuerySelector("#search-suggestions");
        var hxTrigger = suggestions?.GetAttribute("hx-trigger") ?? string.Empty;
        Assert.Contains("suggest-refresh", hxTrigger, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HoverCardHandler_ReturnsPopoverMarkup()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/Manga?handler=HoverCard&id=1");
        request.Headers.Add("HX-Request", "true");

        var response = await _client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        response.EnsureSuccessStatusCode();
        Assert.Contains("Test Manga 1", html);
    }
}
