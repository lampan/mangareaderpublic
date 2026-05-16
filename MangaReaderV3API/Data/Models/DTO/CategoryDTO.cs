using System.Collections.Generic;

namespace MangaReaderAPI.Data.Models.DTO
{
    public class CategoryDTO
    {
        public int CategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public int? ParentCategoryId { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset LastModified { get; set; }
        public List<CategoryDTO> SubCategories { get; set; } = [];
    }
}
