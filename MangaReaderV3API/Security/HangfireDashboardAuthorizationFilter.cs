using Hangfire.Dashboard;
using System.Security.Claims;

namespace MangaReaderAPI.Security
{
    public sealed class HangfireDashboardAuthorizationFilter : IDashboardAuthorizationFilter
    {
        public static bool IsAuthorizedUser(ClaimsPrincipal? user)
        {
            return user?.Identity?.IsAuthenticated == true && user.IsInRole("Admin");
        }

        public bool Authorize(DashboardContext context)
        {
            var httpContext = context.GetHttpContext();
            return IsAuthorizedUser(httpContext.User);
        }
    }
}
