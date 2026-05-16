using System.Threading.Tasks;
using MangaReaderV3.E2ETests.Fixtures;
using Microsoft.Playwright;
using NUnit.Framework;

namespace MangaReaderV3.E2ETests.Tests
{
    [TestFixture]
    [Category("E2E")]
    public partial class UserManagementE2ETests : PlaywrightFixture
    {
        private new async Task LoginAsAdminAsync()
        {
            await Page.GotoAsync(BaseUrl + "/login");
            await Page.GetByLabel("Email").FillAsync("admin@example.com");
            await Page.GetByLabel("Password").FillAsync("SecurePassword123!");
            await Page.ClickAsync("button:has-text('Login')");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(BaseUrl.Replace(":80", "") + "/?$"));
        }

        #region Access Control Tests

        [Test]
        public async Task UserManagement_Should_Be_Accessible_By_AdminAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Assert
            await Expect(Page).ToHaveURLAsync(AdminUsersUrlRegex());
            await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "User Management" })).ToBeVisibleAsync();
        }

        [Test]
        public async Task UserManagement_Should_Redirect_Unauthenticated_To_LoginAsync()
        {
            // Arrange
            await ClearAuthAsync();

            // Act
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Assert - should redirect to login
            await Expect(Page).ToHaveURLAsync(LoginUrlRegex());
        }

        #endregion

        #region Page Elements Tests

        [Test]
        public async Task UserManagement_Should_Show_Search_InputAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Assert
            await Expect(Page.GetByTestId("user-search-input")).ToBeVisibleAsync();
        }

        [Test]
        public async Task UserManagement_Should_Show_Users_TableAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Wait for loading to complete
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            // Assert
            await Expect(Page.GetByTestId("users-table")).ToBeVisibleAsync();
        }

        [Test]
        public async Task UserManagement_Should_Show_Role_FilterAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Assert
            await Expect(Page.GetByTestId("role-filter")).ToBeVisibleAsync();
        }

        [Test]
        public async Task UserManagement_Should_Show_Status_FilterAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Assert
            await Expect(Page.GetByTestId("status-filter")).ToBeVisibleAsync();
        }

        [Test]
        public async Task UserManagement_Should_Show_Deleted_CheckboxAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Assert
            await Expect(Page.GetByTestId("show-deleted-checkbox")).ToBeVisibleAsync();
        }

        #endregion

        #region User List Tests

        [Test]
        public async Task UserManagement_Should_Display_Admin_UserAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Wait for data to load
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            // Assert - admin user should be visible in the table (target Email column specifically)
            await Expect(Page.Locator("td[data-label='Email']:has-text('admin@example.com')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task UserManagement_Should_Show_Action_ButtonsAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");

            // Wait for data to load
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            // Assert - action buttons should be visible
            await Expect(Page.GetByTestId("view-user-btn").First).ToBeVisibleAsync();
        }

        #endregion

        #region Search Tests

        [Test]
        public async Task UserManagement_Search_Should_Filter_UsersAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            // Act - search for admin
            await Page.GetByTestId("user-search-input").FillAsync("admin");

            // Wait for debounce and reload
            await Page.WaitForTimeoutAsync(500);

            // Assert - should still show admin user in the table (target Email column specifically)
            await Expect(Page.Locator("td[data-label='Email']:has-text('admin@example.com')")).ToBeVisibleAsync();
        }

        [Test]
        public async Task UserManagement_Search_Should_Show_No_Results_MessageAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            // Act - search for non-existent user
            var uniqueSearch = $"nonexistent_user_{System.Guid.NewGuid()}";
            await Page.GetByTestId("user-search-input").FillAsync(uniqueSearch);

            // Wait for debounce and reload
            await Page.WaitForTimeoutAsync(500);

            // Assert - should show no users message
            await Expect(Page.Locator("text=No users found")).ToBeVisibleAsync();
        }

        #endregion

        #region View User Details Tests

        [Test]
        public async Task UserManagement_ViewDetails_Should_Open_DialogAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            // Act - click view details button
            await Page.GetByTestId("view-user-btn").First.ClickAsync();

            // Assert - dialog should open
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();
            await Expect(Page.Locator("text=User Details")).ToBeVisibleAsync();
        }

        #endregion

        #region Navigation Tests

        [Test]
        public async Task UserManagement_Should_Be_Accessible_From_Admin_MenuAsync()
        {
            // Arrange
            await LoginAsAdminAsync();

            // Act - find and click User Management link
            await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "User Management" })).ToBeVisibleAsync();
            await Page.GetByRole(AriaRole.Link, new() { Name = "User Management" }).ClickAsync();

            // Assert
            await Expect(Page).ToHaveURLAsync(AdminUsersUrlRegex());
            await Expect(Page.Locator("h3:has-text('User Management')")).ToBeVisibleAsync();
        }

        #endregion

        #region Create User Tests

        [Test]
        public async Task UserManagement_CreateUser_Should_OpenDialogAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            // Act
            await Page.GetByTestId("create-user-btn").ClickAsync();

            // Assert
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("create-user-username")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("create-user-email")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("create-user-password")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("create-user-role")).ToBeVisibleAsync();
        }

        [Test]
        public async Task UserManagement_CreateUser_Should_CreateUser_AndAppearInListAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            var unique = System.Guid.NewGuid().ToString("N")[..8];
            var username = $"e2e_{unique}";
            var email = $"e2e_{unique}@test.com";

            // Act - open dialog and fill
            await Page.GetByTestId("create-user-btn").ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();

            await Page.Locator("[data-testid='create-user-username'] input").FillAsync(username);
            await Page.Locator("[data-testid='create-user-email'] input").FillAsync(email);
            await Page.Locator("[data-testid='create-user-password'] input").FillAsync("E2EPass123!");
            await Page.GetByTestId("create-user-submit-btn").ClickAsync();

            // Wait for dialog to close
            await Expect(Page.Locator(".mud-dialog")).Not.ToBeVisibleAsync(new() { Timeout = 10000 });

            // Search to ensure the new user is loaded into the table view
            await Page.GetByTestId("user-search-input").FillAsync(username);
            await Page.WaitForTimeoutAsync(500);

            // Assert - new user appears in list
            await Expect(Page.Locator($"td[data-label='Email']:has-text('{email}')")).ToBeVisibleAsync(new() { Timeout = 10000 });
        }

        [Test]
        public async Task UserManagement_CreateUser_NewUser_Should_BeAbleToLoginAsync()
        {
            // Arrange - admin creates a new user
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            var unique = System.Guid.NewGuid().ToString("N")[..8];
            var username = $"loginuser_{unique}";
            var email = $"loginuser_{unique}@test.com";
            var password = "LoginPass123!";

            await Page.GetByTestId("create-user-btn").ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();
            await Page.Locator("[data-testid='create-user-username'] input").FillAsync(username);
            await Page.Locator("[data-testid='create-user-email'] input").FillAsync(email);
            await Page.Locator("[data-testid='create-user-password'] input").FillAsync(password);
            await Page.GetByTestId("create-user-submit-btn").ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).Not.ToBeVisibleAsync(new() { Timeout = 10000 });

            // Act - log out, then log in as the new user
            await ClearAuthAsync();
            await Page.GotoAsync(BaseUrl + "/login");
            await Page.GetByLabel("Email").FillAsync(email);
            await Page.GetByLabel("Password").FillAsync(password);
            await Page.ClickAsync("button:has-text('Login')");

            // Assert - landed on the manga library (not bounced back to login)
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Expect(Page).Not.ToHaveURLAsync(LoginUrlRegex(), new() { Timeout = 10000 });
        }

        [Test]
        public async Task UserManagement_CreateUser_DuplicateUsername_Should_ShowErrorAsync()
        {
            // Arrange
            await LoginAsAdminAsync();
            await Page.GotoAsync(BaseUrl + "/admin/users");
            await Page.WaitForSelectorAsync("[data-testid='users-table']", new() { Timeout = 10000 });

            // Act - try to create a user with the admin's username
            await Page.GetByTestId("create-user-btn").ClickAsync();
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();
            await Page.Locator("[data-testid='create-user-username'] input").FillAsync("admin");
            await Page.Locator("[data-testid='create-user-email'] input").FillAsync($"dup_{System.Guid.NewGuid():N}@test.com");
            await Page.Locator("[data-testid='create-user-password'] input").FillAsync("Password123!");
            await Page.GetByTestId("create-user-submit-btn").ClickAsync();

            // Assert - dialog stays open with an error alert
            await Expect(Page.Locator(".mud-dialog")).ToBeVisibleAsync();
            await Expect(Page.Locator(".mud-dialog .mud-alert-filled-error, .mud-dialog .mud-alert")).ToBeVisibleAsync(new() { Timeout = 10000 });
        }

        #endregion

        [System.Text.RegularExpressions.GeneratedRegex(".*admin/users.*")]
        private static partial System.Text.RegularExpressions.Regex AdminUsersUrlRegex();

        [System.Text.RegularExpressions.GeneratedRegex(".*login.*")]
        private static partial System.Text.RegularExpressions.Regex LoginUrlRegex();
    }
}
