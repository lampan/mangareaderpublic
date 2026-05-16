using System.Security.Claims;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Services.Interfaces
{
    public interface IJwtService
    {
        /// <summary>
        /// Generates a JWT token for the specified user
        /// </summary>
        /// <param name="user">The user to generate a token for</param>
        /// <returns>The generated token</returns>
        Task<string> GenerateJwtToken(User user);

        /// <summary>
        /// Generates a refresh token for the specified user
        /// </summary>
        /// <returns>The generated refresh token</returns>
        string GenerateRefreshToken();

        /// <summary>
        /// Gets the principal from an expired token
        /// </summary>
        /// <param name="token">The expired token</param>
        /// <returns>The principal claims</returns>
        ClaimsPrincipal? GetPrincipalFromExpiredToken(string token);

        /// <summary>
        /// Generates both access and refresh tokens for a user
        /// </summary>
        /// <param name="user">The user</param>
        /// <returns>Token response with both tokens</returns>
        Task<TokenResponse> GenerateTokens(User user);
    }
}