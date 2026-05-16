namespace MangaReaderAPI.Data.Messaging.Contracts;

public interface IProcessMangaThumbnailJob
{
    int MangaId { get; }
    string FilePath { get; }
    bool ForceUpdate { get; }
}
