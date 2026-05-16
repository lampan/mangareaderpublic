using MangaReaderAPI.Security;
using System.Security.Claims;

namespace Test.Security
{
    public class HangfireDashboardAuthorizationFilterTests
    {
        [Fact]
        public void IsAuthorizedUser_WithAuthenticatedAdmin_ShouldReturnTrue()
        {
            // Arrange
            var user = new ClaimsPrincipal(
                new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.Name, "admin"),
                    new Claim(ClaimTypes.Role, "Admin")
                ],
                authenticationType: "TestAuth"));

            // Act
            var result = HangfireDashboardAuthorizationFilter.IsAuthorizedUser(user);

            // Assert
            Assert.True(result);
        }

        [Fact]
        public void IsAuthorizedUser_WithoutAdminRole_ShouldReturnFalse()
        {
            // Arrange
            var user = new ClaimsPrincipal(
                new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.Name, "user"),
                    new Claim(ClaimTypes.Role, "User")
                ],
                authenticationType: "TestAuth"));

            // Act
            var result = HangfireDashboardAuthorizationFilter.IsAuthorizedUser(user);

            // Assert
            Assert.False(result);
        }
    }
}
