namespace MangaReaderAPI.Data.Messaging.Contracts;

public interface IScanDirectoryJob
{
    string DirectoryPath { get; }
    bool ForceUpdate { get; }
}

public interface IProcessMangaFileJob
{
    string FilePath { get; }
    bool ForceUpdate { get; }
    string? ScanRootPath { get; }
}

public interface IMangaProcessedEvent
{
    int MangaId { get; }
    string Title { get; }
    string FilePath { get; }
    bool IsNew { get; }
}

