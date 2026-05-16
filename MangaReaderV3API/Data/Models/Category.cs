namespace MangaReaderAPI.Data.Models
{
    public class Category
    {
        public int CategoryId { get; init; } // Primary key
        public string? CategoryName { get; init; } // Name of the category
        public string? Description { get; init; } // Description or summary of the category
        public int? ParentCategoryId { get; init; }

        // Timestamps for sorting
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset LastModified { get; set; }

        // Navigation properties
        public ICollection<Manga>? Mangas { get; init; }
        public Category? ParentCategory { get; init; }
        public ICollection<Category>? SubCategories { get; init; }


        // Additional properties can be added as per your application requirements
    }
}