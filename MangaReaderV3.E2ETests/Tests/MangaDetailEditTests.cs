using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class MangaDetailEditTests : PlaywrightFixture
    {
        private string? _testMangaId;

        [SetUp]
        public new async Task SetupAsync()
        {
            // Create a test manga for edit tests
            var testMangaTitle = $"Edit Test Manga {System.Guid.NewGuid().ToString("N")[..8]}";
            var mangaDto = new
            {
                Title = testMangaTitle,
                Description = "Test manga for edit mode tests.",
                Path = $"/app/EditTestManga/{System.Guid.NewGuid().ToString("N")[..8]}",
                ThumbnailPath = "/app/thumbnails/default.jpg",
                DateAdded = System.DateTimeOffset.UtcNow,
                DateUpdated = System.DateTimeOffset.UtcNow,
                TotalPages = 5
            };

            var response = await ApiRequest!.PostAsync("/api/Manga", new() { DataObject = mangaDto });
            Assert.That(response.Ok, Is.True, $"Failed to create test manga: {response.Status}");

            var json = await response.JsonAsync();
            if (json.HasValue && json.Value.TryGetProperty("mangaId", out var idProp))
            {
                _testMangaId = idProp.ToString();
            }
            Assert.That(_testMangaId, Is.Not.Null, "Failed to capture manga ID from response.");
        }

        [Test]
        public async Task MangaDetail_EditButton_ShouldBeVisible_ForAdminAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();

            // Act - Navigate to a manga detail page
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");

            // Wait for page to load
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Assert - Edit Manga button should be visible
            await Expect(Page.GetByTestId("edit-manga-button")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditButton_ShouldNotBeVisible_ForNonAdminAsync()
        {
            // Arrange - Login as a regular User-role account. Anonymous would now redirect
            // to login under the lockdown, so a real non-admin login is needed to exercise
            // the role-gated UI.
            await ClearAuthAsync();
            await LoginAsNonAdminAsync();

            // Act - Navigate to a manga detail page
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Assert - Edit Manga button should NOT be visible to a non-admin user
            await Expect(Page.GetByTestId("edit-manga-button")).ToHaveCountAsync(0);
        }

        [Test]
        public async Task MangaDetail_EditMode_ShouldShowSaveAndCancelButtonsAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Act - Click Edit Manga button
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");

            // Assert - Save and Cancel buttons should appear
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("cancel-edit-button")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_Cancel_ShouldExitEditModeAsync()
        {
            // Arrange - Login as admin and enter edit mode
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("cancel-edit-button")).ToBeVisibleAsync();

            // Act - Click Cancel
            await Page.ClickAsync("[data-testid=\"cancel-edit-button\"]");

            // Assert - Should exit edit mode
            await Expect(Page.GetByTestId("edit-manga-button")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("save-changes-button")).ToHaveCountAsync(0);
        }

        [Test]
        public async Task MangaDetail_EditMode_ShouldShowTitleInputAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Get original title
            _ = await Page.Locator("h5").First.TextContentAsync();

            // Act - Click Edit Manga button
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");

            // Assert - Title input should appear with original value
            var titleInput = Page.GetByTestId("edit-title-input");
            await Expect(titleInput).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_ShouldShowStatusDropdownAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Act - Click Edit Manga button
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");

            // Assert - Status dropdown should be available (MudSelect renders with label)
            // Look for the MudSelect component container with Status label
            await Expect(Page.GetByTestId("edit-status-select")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_TagsSection_ShouldShowAddTagInputAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Act - Click Edit Manga button
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");

            // Assert - Add Tag input should appear
            await Expect(Page.GetByTestId("add-tag-input")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_Save_ShouldShowSuccessNotificationAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Act - Click Save (without changes - should still succeed)
            await Page.ClickAsync("[data-testid=\"save-changes-button\"]");

            // Assert - Success notification should appear
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Manga updated successfully!");
        }

        [Test]
        public async Task MangaDetail_EditMode_ModifyTitle_ShouldPersistAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Get original title
            var originalTitle = await Page.Locator("h5").First.TextContentAsync();

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Modify title
            var titleInput = Page.GetByTestId("edit-title-input");
            await titleInput.ClearAsync();
            var newTitle = $"Modified Title {System.DateTime.Now.Ticks}";
            await titleInput.FillAsync(newTitle);

            // Act - Save
            await Page.ClickAsync("[data-testid=\"save-changes-button\"]");

            // Wait for save to complete
            await Expect(Page.Locator(".mud-snackbar-content-message").First).ToHaveTextAsync("Manga updated successfully!");

            // Assert - Title should be updated in the UI
            await Expect(Page.Locator($"h5:has-text('{newTitle}')")).ToBeVisibleAsync();

            // Cleanup - Restore original title
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            var restoreInput = Page.GetByTestId("edit-title-input");
            await restoreInput.ClearAsync();
            await restoreInput.FillAsync(originalTitle ?? "Test Manga");
            await Page.ClickAsync("[data-testid=\"save-changes-button\"]");
        }

        [Test]
        public async Task MangaDetail_EditMode_AddTag_ShouldAppearInListAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Act - Add a new tag using placeholder to find the input
            var newTagName = $"testtag{System.DateTime.Now.Ticks % 10000}";
            var tagInput = Page.GetByTestId("add-tag-input");
            await tagInput.FillAsync(newTagName);
            await tagInput.PressAsync("Enter");
            await Task.Delay(100); // Small wait for UI update

            // Assert - New tag should appear as a chip
            await Expect(Page.Locator($".mud-chip:has-text('{newTagName}')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_RemoveTag_ShouldDisappearFromListAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // First add a tag to remove
            var tagToRemove = $"removeme{System.DateTime.Now.Ticks % 10000}";
            var tagInput = Page.GetByTestId("add-tag-input");
            await tagInput.FillAsync(tagToRemove);
            await tagInput.PressAsync("Enter");
            await Expect(Page.Locator($".mud-chip:has-text('{tagToRemove}')")).ToBeVisibleAsync();

            // Act - Remove the tag by clicking the close button on the chip
            // MudChip close button is typically an SVG icon within the chip
            var chipCloseButton = Page.Locator($".mud-chip:has-text('{tagToRemove}') button").First;
            await chipCloseButton.ClickAsync();

            // Assert - Tag should disappear
            await Expect(Page.Locator($".mud-chip:has-text('{tagToRemove}')")).ToHaveCountAsync(0);
        }

        [Test]
        public async Task MangaDetail_EditMode_AddAuthor_ShouldAppearInListAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Act - Add a new author (first "Type and press Enter" input)
            var newAuthorName = $"TestAuthor{System.DateTime.Now.Ticks % 10000}";
            var authorInput = Page.GetByTestId("add-author-input");
            await authorInput.FillAsync(newAuthorName);
            await authorInput.PressAsync("Enter");
            await Task.Delay(100); // Small wait for UI update

            // Assert - New author should appear as a chip
            await Expect(Page.Locator($".mud-chip:has-text('{newAuthorName}')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_ChangeLanguage_ShouldUpdateDropdownAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Act - Click on Language dropdown (MudSelect) and select a different language
            var languageSelect = Page.GetByTestId("edit-language-select");
            await languageSelect.ClickAsync();
            await Page.Locator(".mud-popover-open .mud-list-item:has-text('japanese')").ClickAsync();

            // Assert - Language dropdown should show the selected value in the input text
            // Assert - Language dropdown should show the selected value
            await Expect(languageSelect).ToHaveValueAsync("japanese");
        }

        [Test]
        public async Task MangaDetail_EditMode_AddCharacter_ShouldAppearInListAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Act - Add a new character (input after Author, Artist, Tags)
            var newCharacterName = $"TestChar{System.DateTime.Now.Ticks % 10000}";
            var characterInput = Page.GetByTestId("add-character-input");
            await characterInput.FillAsync(newCharacterName);
            await characterInput.PressAsync("Enter");
            await Task.Delay(100); // Small wait for UI update

            // Assert - New character should appear as a chip
            await Expect(Page.Locator($".mud-chip:has-text('{newCharacterName}')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_AddParody_ShouldAppearInListAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Act - Add a new parody (input after Author, Artist, Tags, Character)
            var newParodyName = $"TestParody{System.DateTime.Now.Ticks % 10000}";
            var parodyInput = Page.GetByTestId("add-parody-input");
            await parodyInput.FillAsync(newParodyName);
            await parodyInput.PressAsync("Enter");
            await Task.Delay(100); // Small wait for UI update

            // Assert - New parody should appear as a chip
            await Expect(Page.Locator($".mud-chip:has-text('{newParodyName}')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_FetchMetadataButton_ShouldBeDisabledInEditModeAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Assert - Find Metadata button should be disabled
            var fetchButton = Page.GetByTestId("find-metadata-btn");
            await Expect(fetchButton).ToBeDisabledAsync();
        }

        [Test]
        public async Task MangaDetail_EditMode_RegenThumbnailButton_ShouldBeDisabledInEditModeAsync()
        {
            // Arrange - Login as admin
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + $"/manga/{_testMangaId}");
            await Page.WaitForSelectorAsync("text=Start Reading", new() { Timeout = 10000 });

            // Enter edit mode
            await Page.ClickAsync("[data-testid=\"edit-manga-button\"]");
            await Expect(Page.GetByTestId("save-changes-button")).ToBeVisibleAsync();

            // Assert - Regen Thumbnail button should be disabled
            var regenButton = Page.Locator("button:has-text('Regen Thumbnail')");
            await Expect(regenButton).ToBeDisabledAsync();
        }

        [GeneratedRegex(".*manga/\\d+")]
        private static partial Regex MangaDetailUrlRegex();
    }
}
