using System.ComponentModel.DataAnnotations;

namespace MangaReaderAPI.Data.Models.DTO;

public class RateMangaRequest
{
    [Range(1, 5)]
    public int Rating { get; set; }
}
