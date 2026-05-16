using System;

namespace MangaReaderAPI.Enums
{
    /// <summary>
    /// Enum representing supported file extensions for manga files
    /// </summary>
    [Flags]
    public enum FileExtensionType
    {
        None = 0,
        Zip = 1 << 0,
        Cbz = 1 << 1,
        Rar = 1 << 2,
        Cbr = 1 << 3,

        // Metadata file extensions
        Json = 1 << 5,
        Yaml = 1 << 6,
        Yml = 1 << 7,

        // Image file extensions
        Jpg = 1 << 8,
        Jpeg = 1 << 9,
        Png = 1 << 10,
        Gif = 1 << 11,
        Webp = 1 << 12,
        Bmp = 1 << 13,

        // Grouped categories
        ArchiveFormats = Zip | Cbz | Rar | Cbr,
        MetadataFormats = Json | Yaml | Yml,
        ImageFormats = Jpg | Jpeg | Png | Gif | Webp | Bmp,
        AllSupported = ArchiveFormats
    }
}