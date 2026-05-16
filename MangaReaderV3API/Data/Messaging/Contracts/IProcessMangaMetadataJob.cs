namespace MangaReaderAPI.Data.Messaging.Contracts;

public interface IProcessMangaMetadataJob
{
    int MangaId { get; }
    string FilePath { get; }
    string? MetadataPath { get; }
    bool ForceUpdate { get; }
}
