namespace MangaReaderAPI.Data.Messaging.Contracts
{
    /// <summary>
    /// Contract for processing a batch of manga (e.g. metadata extraction, thumbnail generation).
    /// Used during large scans to reduce the number of individual messages in the queue.
    /// </summary>
    public interface IProcessMangaBatchJob
    {
        /// <summary>
        /// List of manga to process in this batch.
        /// </summary>
        List<MangaBatchItem> Items { get; }

        /// <summary>
        /// Whether to force update existing metadata/thumbnails.
        /// </summary>
        bool ForceUpdate { get; }
    }

    public class MangaBatchItem
    {
        public int MangaId { get; set; }
        public string FilePath { get; set; } = string.Empty;
    }
}
