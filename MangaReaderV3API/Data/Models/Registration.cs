using System.ComponentModel.DataAnnotations;

namespace MangaReaderAPI.Data.Models;

public class Registration
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 12)]
    public string Password { get; set; } = string.Empty;

    [Required]
    [Compare("Password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Required]
    public string Username { get; set; } = string.Empty;
    // Add more fields as necessary
}