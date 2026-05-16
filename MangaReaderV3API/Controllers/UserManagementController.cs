using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Repositories;
using MangaReaderAPI.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace MangaReaderAPI.Controllers;

/// <summary>
/// Controller for admin user management operations
/// </summary>
[Route("api/admin/users")]
[ApiController]
[Authorize(Roles = "Admin")]
public class UserManagementController(
    UserManager<User> userManager,
    RoleManager<IdentityRole> roleManager,
    IUserManagementRepository userRepository,
    ILogger<UserManagementController> logger) : ControllerBase
{
    /// <summary>
    /// Gets a paginated list of users with optional filtering
    /// </summary>
    /// <param name="search">Search term for username or email</param>
    /// <param name="role">Filter by role name</param>
    /// <param name="locked">Filter by locked status</param>
    /// <param name="includeDeleted">Include soft-deleted users</param>
    /// <param name="page">Page number (1-based)</param>
    /// <param name="pageSize">Number of items per page</param>
    /// <returns>List of users with pagination info</returns>
    [HttpGet]
    [ProducesResponseType(typeof(PagedUserResponse), 200)]
    [ProducesResponseType(typeof(ApiErrorResponse), 401)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] string? search = null,
        [FromQuery] string? role = null,
        [FromQuery] bool? locked = null,
        [FromQuery] bool includeDeleted = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;
        if (pageSize > 100) pageSize = 100;

        var (users, totalCount) = await userRepository.GetUsersAsync(
            search, role, locked, includeDeleted, page, pageSize);

        return Ok(new PagedUserResponse
        {
            Users = users,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        });
    }

    /// <summary>
    /// Gets detailed information about a specific user
    /// </summary>
    /// <param name="id">User's unique identifier</param>
    /// <returns>User details with activity information</returns>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(AdminUserDetailDTO), 200)]
    [ProducesResponseType(typeof(ApiErrorResponse), 404)]
    public async Task<IActionResult> GetUserDetail(string id)
    {
        var userDetail = await userRepository.GetUserDetailAsync(id);
        if (userDetail == null)
        {
            return this.ApiNotFound("User not found");
        }

        return Ok(userDetail);
    }

    /// <summary>
    /// Creates a new user account (admin-only). Use this when public registration is disabled.
    /// </summary>
    /// <param name="request">New-user details including credentials and optional initial role</param>
    /// <returns>The created user's admin DTO</returns>
    [HttpPost]
    [ProducesResponseType(typeof(AdminUserDTO), 200)]
    [ProducesResponseType(typeof(ApiErrorResponse), 400)]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request)
    {
        if (!ModelState.IsValid)
        {
            return this.ApiBadRequest("Validation failed", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
        }

        var existingByEmail = await userManager.FindByEmailAsync(request.Email);
        var existingByName = await userManager.FindByNameAsync(request.Username);
        if (existingByEmail != null || existingByName != null)
        {
            return this.ApiBadRequest("A user with that email or username already exists");
        }

        var roleToAssign = string.IsNullOrWhiteSpace(request.Role) ? "User" : request.Role;
        if (!await roleManager.RoleExistsAsync(roleToAssign))
        {
            return this.ApiBadRequest($"Role '{roleToAssign}' does not exist");
        }

        var user = new User
        {
            Email = request.Email,
            UserName = request.Username,
            SecurityStamp = Guid.NewGuid().ToString(),
            LockoutEnabled = true
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            return this.ApiBadRequest("Failed to create user", createResult.Errors.Select(e => e.Description));
        }

        var roleResult = await userManager.AddToRoleAsync(user, roleToAssign);
        if (!roleResult.Succeeded)
        {
            return this.ApiBadRequest("User created but role assignment failed", roleResult.Errors.Select(e => e.Description));
        }

        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        logger.LogInformation("User {UserId} ({UserName}) created by admin {AdminId} with role {Role}",
            user.Id, user.UserName, adminId, roleToAssign);

        return Ok(new AdminUserDTO
        {
            Id = user.Id,
            Username = user.UserName ?? string.Empty,
            Email = user.Email ?? string.Empty,
            Roles = [roleToAssign],
            IsLockedOut = false,
            IsDeleted = false
        });
    }

    /// <summary>
    /// Updates roles for a user
    /// </summary>
    /// <param name="id">User's unique identifier</param>
    /// <param name="request">Role update request</param>
    /// <returns>Updated user information</returns>
    [HttpPut("{id}/roles")]
    [ProducesResponseType(typeof(AdminUserDTO), 200)]
    [ProducesResponseType(typeof(ApiErrorResponse), 400)]
    [ProducesResponseType(typeof(ApiErrorResponse), 404)]
    public async Task<IActionResult> UpdateUserRoles(string id, [FromBody] UpdateUserRolesRequest request)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        // Prevent admin from removing their own Admin role
        if (id == currentUserId && !request.Roles.Contains("Admin", StringComparer.OrdinalIgnoreCase))
        {
            return this.ApiBadRequest("You cannot remove your own Admin role");
        }

        var user = await userManager.FindByIdAsync(id);
        if (user == null)
        {
            return this.ApiNotFound("User not found");
        }

        // Validate all roles exist
        var validRoles = new List<string>();
        foreach (var role in request.Roles)
        {
            if (await roleManager.RoleExistsAsync(role))
            {
                validRoles.Add(role);
            }
            else
            {
                logger.LogWarning("Attempted to assign non-existent role: {Role}", role);
            }
        }

        if (validRoles.Count == 0)
        {
            return this.ApiBadRequest("At least one valid role must be specified");
        }

        // Get current roles and calculate changes
        var currentRoles = await userManager.GetRolesAsync(user);

        // Remove roles that are no longer assigned
        var rolesToRemove = currentRoles.Except(validRoles, StringComparer.OrdinalIgnoreCase).ToList();
        if (rolesToRemove.Count > 0)
        {
            var removeResult = await userManager.RemoveFromRolesAsync(user, rolesToRemove);
            if (!removeResult.Succeeded)
            {
                return this.ApiBadRequest("Failed to remove roles", removeResult.Errors.Select(e => e.Description));
            }
        }

        // Add new roles
        var rolesToAdd = validRoles.Except(currentRoles, StringComparer.OrdinalIgnoreCase).ToList();
        if (rolesToAdd.Count > 0)
        {
            var addResult = await userManager.AddToRolesAsync(user, rolesToAdd);
            if (!addResult.Succeeded)
            {
                return this.ApiBadRequest("Failed to add roles", addResult.Errors.Select(e => e.Description));
            }
        }

        logger.LogInformation("User {UserId} roles updated by admin {AdminId}. Removed: {Removed}, Added: {Added}",
            id, currentUserId, string.Join(", ", rolesToRemove), string.Join(", ", rolesToAdd));

        // Return updated user info
        var updatedRoles = await userManager.GetRolesAsync(user);
        var stats = await userRepository.GetUserStatsAsync(id);
        var now = DateTimeOffset.UtcNow;

        return Ok(new AdminUserDTO
        {
            Id = user.Id,
            Username = user.UserName ?? string.Empty,
            Email = user.Email ?? string.Empty,
            Roles = updatedRoles.ToList(),
            IsLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd > now,
            LockoutEnd = user.LockoutEnd,
            IsDeleted = user.IsDeleted,
            DeletedAt = user.DeletedAt,
            FavoritesCount = stats.FavoritesCount,
            ReadingProgressCount = stats.ReadingProgressCount,
            CompletedMangaCount = stats.CompletedCount,
            RatingsCount = stats.RatingsCount,
            TotalReadingTimeSeconds = stats.TotalReadingTime
        });
    }

    /// <summary>
    /// Locks a user account (prevents login)
    /// </summary>
    /// <param name="id">User's unique identifier</param>
    /// <returns>Success message</returns>
    [HttpPost("{id}/lock")]
    [ProducesResponseType(typeof(string), 200)]
    [ProducesResponseType(typeof(ApiErrorResponse), 400)]
    [ProducesResponseType(typeof(ApiErrorResponse), 404)]
    public async Task<IActionResult> LockUser(string id)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (id == currentUserId)
        {
            return this.ApiBadRequest("You cannot lock your own account");
        }

        var user = await userManager.FindByIdAsync(id);
        if (user == null)
        {
            return this.ApiNotFound("User not found");
        }

        // Set lockout to max value for permanent lock
        var result = await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        if (!result.Succeeded)
        {
            return this.ApiBadRequest("Failed to lock user", result.Errors.Select(e => e.Description));
        }

        // Also invalidate refresh token
        user.RefreshToken = null;
        await userManager.UpdateAsync(user);

        logger.LogInformation("User {UserId} locked by admin {AdminId}", id, currentUserId);

        return Ok("User locked successfully");
    }

    /// <summary>
    /// Unlocks a user account
    /// </summary>
    /// <param name="id">User's unique identifier</param>
    /// <returns>Success message</returns>
    [HttpPost("{id}/unlock")]
    [ProducesResponseType(typeof(string), 200)]
    [ProducesResponseType(typeof(ApiErrorResponse), 404)]
    public async Task<IActionResult> UnlockUser(string id)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        var user = await userManager.FindByIdAsync(id);
        if (user == null)
        {
            return this.ApiNotFound("User not found");
        }

        var result = await userManager.SetLockoutEndDateAsync(user, null);
        if (!result.Succeeded)
        {
            return this.ApiBadRequest("Failed to unlock user", result.Errors.Select(e => e.Description));
        }

        // Also reset lockout count
        await userManager.ResetAccessFailedCountAsync(user);

        logger.LogInformation("User {UserId} unlocked by admin {AdminId}", id, currentUserId);

        return Ok("User unlocked successfully");
    }

    /// <summary>
    /// Deletes a user account
    /// </summary>
    /// <param name="id">User's unique identifier</param>
    /// <param name="permanent">If true, permanently deletes user and all data. If false (default), soft deletes.</param>
    /// <returns>Success message</returns>
    [HttpDelete("{id}")]
    [ProducesResponseType(typeof(string), 200)]
    [ProducesResponseType(typeof(ApiErrorResponse), 400)]
    [ProducesResponseType(typeof(ApiErrorResponse), 404)]
    public async Task<IActionResult> DeleteUser(string id, [FromQuery] bool permanent = false)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (id == currentUserId)
        {
            return this.ApiBadRequest("You cannot delete your own account");
        }

        var user = await userManager.FindByIdAsync(id);
        if (user == null)
        {
            return this.ApiNotFound("User not found");
        }

        if (permanent)
        {
            // Hard delete - permanently removes user and cascades to related data
            var result = await userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                return this.ApiBadRequest("Failed to delete user", result.Errors.Select(e => e.Description));
            }

            logger.LogWarning("User {UserId} permanently deleted by admin {AdminId}", id, currentUserId);
            return Ok("User permanently deleted");
        }
        else
        {
            // Soft delete - mark as deleted but preserve data
            user.IsDeleted = true;
            user.DeletedAt = DateTimeOffset.UtcNow;
            user.RefreshToken = null;

            // Also lock the account
            await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);

            var result = await userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return this.ApiBadRequest("Failed to delete user", result.Errors.Select(e => e.Description));
            }

            logger.LogInformation("User {UserId} soft-deleted by admin {AdminId}", id, currentUserId);
            return Ok("User deleted successfully");
        }
    }

    /// <summary>
    /// Restores a soft-deleted user account
    /// </summary>
    /// <param name="id">User's unique identifier</param>
    /// <returns>Success message</returns>
    [HttpPost("{id}/restore")]
    [ProducesResponseType(typeof(string), 200)]
    [ProducesResponseType(typeof(ApiErrorResponse), 400)]
    [ProducesResponseType(typeof(ApiErrorResponse), 404)]
    public async Task<IActionResult> RestoreUser(string id)
    {
        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        var user = await userManager.FindByIdAsync(id);
        if (user == null)
        {
            return this.ApiNotFound("User not found");
        }

        if (!user.IsDeleted)
        {
            return this.ApiBadRequest("User is not deleted");
        }

        user.IsDeleted = false;
        user.DeletedAt = null;

        // Unlock the account
        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);

        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            return this.ApiBadRequest("Failed to restore user", result.Errors.Select(e => e.Description));
        }

        logger.LogInformation("User {UserId} restored by admin {AdminId}", id, currentUserId);

        return Ok("User restored successfully");
    }

    /// <summary>
    /// Gets all available roles
    /// </summary>
    /// <returns>List of role names</returns>
    [HttpGet("roles")]
    [ProducesResponseType(typeof(List<string>), 200)]
    public IActionResult GetAvailableRoles()
    {
        var roles = roleManager.Roles.Select(r => r.Name ?? string.Empty).Where(r => !string.IsNullOrEmpty(r)).ToList();
        return Ok(roles);
    }
}

/// <summary>
/// Request body for admin user creation
/// </summary>
public class CreateUserRequest
{
    /// <summary>Username for the new account</summary>
    [Required]
    public string Username { get; set; } = string.Empty;

    /// <summary>Email address for the new account</summary>
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    /// <summary>Initial password (must satisfy Identity password policy)</summary>
    [Required]
    [StringLength(100, MinimumLength = 12)]
    public string Password { get; set; } = string.Empty;

    /// <summary>Optional role to assign on creation. Defaults to "User" if not provided.</summary>
    public string? Role { get; set; }
}

/// <summary>
/// Response wrapper for paginated user list
/// </summary>
public class PagedUserResponse
{
    /// <summary>
    /// List of users
    /// </summary>
    public List<AdminUserDTO> Users { get; set; } = [];

    /// <summary>
    /// Total number of users matching the filter
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// Current page number
    /// </summary>
    public int Page { get; set; }

    /// <summary>
    /// Number of items per page
    /// </summary>
    public int PageSize { get; set; }

    /// <summary>
    /// Total number of pages
    /// </summary>
    public int TotalPages { get; set; }
}
