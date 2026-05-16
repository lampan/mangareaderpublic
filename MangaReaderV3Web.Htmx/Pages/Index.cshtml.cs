using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MangaReaderV3Web.Htmx.Pages;

public class IndexModel : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Manga/Index");
}
