using AngleSharp;
using AngleSharp.Dom;
using System.Globalization;
using MangaReaderV3Web.Htmx.Tests.Helpers;

namespace MangaReaderV3Web.Htmx.Tests.Integration;

public class PaginationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public PaginationTests(CustomWebApplicationFactory factory)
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

    // --- Pagination visibility ---

    [Fact]
    public async Task Pagination_NotShown_WhenSinglePage()
    {
        _factory.MockHandler.SearchResult = TestData.CreateSinglePageResult(5);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var paginationJoins = doc.QuerySelectorAll(".join");
        // If there's only one page, no pagination .join elements should be rendered
        // (the filter form may have other elements, but no .join from pagination)
        var paginationButtons = doc.QuerySelectorAll(".join-item");
        Assert.Equal(0, paginationButtons.Length);
    }

    [Fact]
    public async Task Pagination_Shown_WhenMultiplePages()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var paginationButtons = doc.QuerySelectorAll(".join-item");
        Assert.True(paginationButtons.Length > 0);
    }

    [Fact]
    public async Task Pagination_TopAndBottomRendered()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        // Should have 2 .join elements (top and bottom pagination)
        var joins = doc.QuerySelectorAll(".join");
        Assert.Equal(2, joins.Length);
    }

    // --- First/Last page buttons ---

    [Fact]
    public async Task FirstPageButton_DisabledOnPage1()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var firstBtns = doc.QuerySelectorAll(".join-item")
            .Where(b => b.QuerySelector(".material-icons")?.TextContent.Trim() == "first_page")
            .ToList();
        Assert.True(firstBtns.Count > 0);
        // On page 1, first page button should be disabled
        Assert.All(firstBtns, btn =>
            Assert.Contains("btn-disabled", btn.ClassName!));
    }

    [Fact]
    public async Task LastPageButton_DisabledOnLastPage()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 3, totalPages: 3);

        var response = await _client.GetAsync("/Manga?pageNumber=3");
        var doc = await ParseHtml(response);

        var lastBtns = doc.QuerySelectorAll(".join-item")
            .Where(b => b.QuerySelector(".material-icons")?.TextContent.Trim() == "last_page")
            .ToList();
        Assert.True(lastBtns.Count > 0);
        Assert.All(lastBtns, btn =>
            Assert.Contains("btn-disabled", btn.ClassName!));
    }

    [Fact]
    public async Task FirstPageButton_EnabledOnPage2()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 2, totalPages: 3);

        var response = await _client.GetAsync("/Manga?pageNumber=2");
        var doc = await ParseHtml(response);

        var firstBtns = doc.QuerySelectorAll(".join-item")
            .Where(b => b.QuerySelector(".material-icons")?.TextContent.Trim() == "first_page")
            .ToList();
        Assert.True(firstBtns.Count > 0);
        // At least one should NOT be disabled (it should have hx-get)
        Assert.Contains(firstBtns, b => b.GetAttribute("hx-get") != null);
    }

    [Fact]
    public async Task LastPageButton_EnabledOnPage1()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var lastBtns = doc.QuerySelectorAll(".join-item")
            .Where(b => b.QuerySelector(".material-icons")?.TextContent.Trim() == "last_page")
            .ToList();
        Assert.True(lastBtns.Count > 0);
        Assert.Contains(lastBtns, b => b.GetAttribute("hx-get") != null);
    }

    // --- Previous/Next page buttons ---

    [Fact]
    public async Task PrevButton_DisabledOnPage1()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var prevBtns = doc.QuerySelectorAll(".join-item")
            .Where(b => b.QuerySelector(".material-icons")?.TextContent.Trim() == "chevron_left")
            .ToList();
        Assert.True(prevBtns.Count > 0);
        Assert.All(prevBtns, btn =>
            Assert.Contains("btn-disabled", btn.ClassName!));
    }

    [Fact]
    public async Task NextButton_DisabledOnLastPage()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 3, totalPages: 3);

        var response = await _client.GetAsync("/Manga?pageNumber=3");
        var doc = await ParseHtml(response);

        var nextBtns = doc.QuerySelectorAll(".join-item")
            .Where(b => b.QuerySelector(".material-icons")?.TextContent.Trim() == "chevron_right")
            .ToList();
        Assert.True(nextBtns.Count > 0);
        Assert.All(nextBtns, btn =>
            Assert.Contains("btn-disabled", btn.ClassName!));
    }

    [Fact]
    public async Task PrevButton_EnabledOnPage2()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 2, totalPages: 3);

        var response = await _client.GetAsync("/Manga?pageNumber=2");
        var doc = await ParseHtml(response);

        var prevBtns = doc.QuerySelectorAll(".join-item")
            .Where(b => b.QuerySelector(".material-icons")?.TextContent.Trim() == "chevron_left")
            .ToList();
        Assert.Contains(prevBtns, b => b.GetAttribute("hx-get") != null);
    }

    [Fact]
    public async Task NextButton_EnabledOnPage1()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var nextBtns = doc.QuerySelectorAll(".join-item")
            .Where(b => b.QuerySelector(".material-icons")?.TextContent.Trim() == "chevron_right")
            .ToList();
        Assert.Contains(nextBtns, b => b.GetAttribute("hx-get") != null);
    }

    // --- Page number buttons ---

    [Fact]
    public async Task PageNumbers_CurrentPageHighlighted()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 2, totalPages: 3);

        var response = await _client.GetAsync("/Manga?pageNumber=2");
        var doc = await ParseHtml(response);

        // Current page should have btn-primary class
        var activeBtns = doc.QuerySelectorAll(".join-item.btn-primary");
        Assert.True(activeBtns.Length >= 1); // at least top pagination (could be 2 if bottom)
        Assert.All(activeBtns, btn =>
            Assert.Equal("2", btn.TextContent.Trim()));
    }

    [Fact]
    public async Task PageNumbers_OtherPagesHaveHxGet()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        // Pages 2 and 3 should have hx-get but NOT btn-primary
        var nonActiveBtns = doc.QuerySelectorAll(".join-item")
            .Where(b =>
                !b.ClassName!.Contains("btn-disabled") &&
                !b.ClassName.Contains("btn-primary") &&
                b.GetAttribute("hx-get") != null &&
                int.TryParse(b.TextContent.Trim(), out _))
            .ToList();
        Assert.True(nonActiveBtns.Count > 0);
    }

    [Fact]
    public async Task PageNumbers_HaveHtmxTarget()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var btnsWithHxGet = doc.QuerySelectorAll(".join-item[hx-get]");
        Assert.All(btnsWithHxGet, btn =>
            Assert.Equal("#manga-list-content", btn.GetAttribute("hx-target")));
    }

    [Fact]
    public async Task PageNumbers_HaveHxPushUrl()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var btnsWithHxGet = doc.QuerySelectorAll(".join-item[hx-get]");
        Assert.All(btnsWithHxGet, btn =>
            Assert.Equal("true", btn.GetAttribute("hx-push-url")));
    }

    // --- Ellipsis for many pages ---

    [Fact]
    public async Task Pagination_ShowsEllipsis_ForManyPages()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 240, pageNumber: 1, totalPages: 10);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        // Should have "..." ellipsis button
        var ellipsis = doc.QuerySelectorAll(".join-item")
            .Where(b => b.TextContent.Trim() == "...")
            .ToList();
        Assert.True(ellipsis.Count > 0, "Should have ellipsis for 10+ pages");

        var pageButtons = doc.QuerySelectorAll(".join-item[hx-get]")
            .Select(b => b.TextContent.Trim())
            .ToList();
        Assert.Contains("10", pageButtons);
        Assert.DoesNotContain("9", pageButtons);
    }

    [Fact]
    public async Task Pagination_NoEllipsis_ForFewPages()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var ellipsis = doc.QuerySelectorAll(".join-item")
            .Where(b => b.TextContent.Trim() == "...")
            .ToList();
        Assert.Empty(ellipsis);
    }

    [Fact]
    public async Task Pagination_EllipsisIsDisabled()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 240, pageNumber: 1, totalPages: 10);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var ellipsis = doc.QuerySelectorAll(".join-item")
            .Where(b => b.TextContent.Trim() == "...")
            .ToList();
        Assert.All(ellipsis, el =>
            Assert.Contains("btn-disabled", el.ClassName!));
    }

    // --- Page numbers for different total page counts ---

    [Fact]
    public async Task Pagination_Shows_AllPages_When5Pages()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 120, pageNumber: 1, totalPages: 5);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        // Should show all 5 pages (no ellipsis)
        var pageNums = doc.QuerySelectorAll(".join-item")
            .Where(b => int.TryParse(b.TextContent.Trim(), out _))
            .Select(b => int.Parse(b.TextContent.Trim(), CultureInfo.InvariantCulture))
            .Distinct()
            .OrderBy(x => x)
            .ToList();

        Assert.Contains(1, pageNums);
        Assert.Contains(5, pageNums);
    }

    [Fact]
    public async Task Pagination_Shows_AllPages_When8Pages()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 192, pageNumber: 1, totalPages: 8);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var ellipsis = doc.QuerySelectorAll(".join-item")
            .Where(b => b.TextContent.Trim() == "...")
            .ToList();
        // 8 pages should show all numbers without ellipsis (boundary case)
        Assert.Empty(ellipsis);
    }

    [Fact]
    public async Task Pagination_CurrentPage_InMiddleOfLargeRange()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 480, pageNumber: 10, totalPages: 20);

        var response = await _client.GetAsync("/Manga?pageNumber=10");
        var doc = await ParseHtml(response);

        // Page 10 should be highlighted
        var activeBtns = doc.QuerySelectorAll(".join-item.btn-primary");
        Assert.True(activeBtns.Length >= 1);
        Assert.Contains(activeBtns, b => b.TextContent.Trim() == "10");

        // Should show page 1 (first pages) and page 20 (last page)
        var pageNums = doc.QuerySelectorAll(".join-item")
            .Where(b => int.TryParse(b.TextContent.Trim(), out _))
            .Select(b => int.Parse(b.TextContent.Trim(), CultureInfo.InvariantCulture))
            .Distinct()
            .ToList();
        Assert.Contains(1, pageNums);
        Assert.Contains(20, pageNums);
        Assert.Contains(10, pageNums);
        Assert.Contains(9, pageNums);
        Assert.Contains(11, pageNums);
        Assert.DoesNotContain(2, pageNums);
        Assert.DoesNotContain(19, pageNums);
    }

    [Fact]
    public async Task Pagination_ButtonsUsePageNumberQueryParam()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var pageTwoButtons = doc.QuerySelectorAll(".join-item[hx-get]")
            .Where(b => b.TextContent.Trim() == "2")
            .ToList();

        Assert.NotEmpty(pageTwoButtons);
        Assert.All(pageTwoButtons, btn =>
        {
            var hxGet = btn.GetAttribute("hx-get");
            Assert.NotNull(hxGet);
            Assert.Contains("pageNumber=2", hxGet!, StringComparison.Ordinal);
            Assert.DoesNotContain("page=2", hxGet!, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Pagination_ButtonsAreTypeButton_NotSubmit()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga");
        var doc = await ParseHtml(response);

        var buttons = doc.QuerySelectorAll(".join-item").Where(e => e.TagName == "BUTTON").ToList();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, b => Assert.Equal("button", b.GetAttribute("type")));
    }

    [Fact]
    public async Task Pagination_PreservesDisplaySettingsInHxGetUrls()
    {
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 1, totalPages: 3);

        var response = await _client.GetAsync("/Manga?pageSize=48&thumbScale=130&gridGap=24&cardWidth=220");
        var doc = await ParseHtml(response);

        var pageTwo = doc.QuerySelectorAll(".join-item[hx-get]")
            .FirstOrDefault(b => b.TextContent.Trim() == "2");
        Assert.NotNull(pageTwo);

        var hxGet = pageTwo!.GetAttribute("hx-get");
        Assert.NotNull(hxGet);
        Assert.Contains("pageSize=48", hxGet!, StringComparison.Ordinal);
        Assert.Contains("thumbScale=130", hxGet!, StringComparison.Ordinal);
        Assert.Contains("gridGap=24", hxGet!, StringComparison.Ordinal);
        Assert.Contains("cardWidth=220", hxGet!, StringComparison.Ordinal);
    }

    // --- Scroll-to-top regression ---

    [Fact]
    public async Task MangaListContent_HasScrollToTopOnAfterSwap()
    {
        // Regression: clicking a pagination button performed the HTMX swap but left the
        // browser scrolled to the bottom.
        //
        // Approach: hx-on:htmx:after-swap on the persistent #manga-list-content div
        // calls htmxScrollToTop() (defined in _Layout.cshtml) which scrolls both
        // window and .drawer-content to the top.
        //
        // Why not hx-on:htmx:after-swap on the buttons: buttons live inside the swap
        // target so they are destroyed before the event fires.
        // Why not hx-swap scroll:window:top: the scroll container is .drawer-content
        // (DaisyUI drawer), not window, so window.scrollTo has no effect.
        // Why target div and not a document listener: the target div persists across
        // every innerHTML swap, so the handler reliably fires on every pagination click.
        _factory.MockHandler.SearchResult = TestData.CreatePagedResult(
            itemCount: 5, totalCount: 50, pageNumber: 3, totalPages: 10);

        var response = await _client.GetAsync("/Manga?pageNumber=3");
        var doc = await ParseHtml(response);

        // The persistent target div must carry the after-swap scroll handler.
        var listContent = doc.QuerySelector("#manga-list-content");
        Assert.NotNull(listContent);
        var afterSwapAttr = listContent!.GetAttribute("hx-on:htmx:after-swap")
                         ?? listContent.GetAttribute("hx-on--htmx-after-swap");
        Assert.NotNull(afterSwapAttr);
        Assert.Contains("htmxScrollToTop", afterSwapAttr!, StringComparison.Ordinal);

        // Pagination buttons themselves must NOT carry data-scroll-top (no longer needed).
        var activeButtons = doc.QuerySelectorAll(".join-item[hx-get]").ToList();
        Assert.NotEmpty(activeButtons);
        Assert.All(activeButtons, btn =>
            Assert.Null(btn.GetAttribute("data-scroll-top")));
    }
}
