namespace MangaReaderAPI.Data.Messaging.Contracts
{
    public interface ICreateBackupJob
    {
        string JobId { get; }
        string UserId { get; }
    }

    public interface IRestoreBackupJob
    {
        string JobId { get; }
        string FilePath { get; }
        string UserId { get; }
    }

    public interface IImportOldBackupJob
    {
        string JobId { get; }
        string FilePath { get; }
        string UserId { get; }
    }
}
