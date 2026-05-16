using MangaReaderAPI.Services;

namespace MangaReaderAPI.Services.Interfaces
{
    public interface IRabbitMQService
    {
        Task<List<QueueInfo>> GetQueuesAsync();
        Task<List<NodeInfo>> GetNodesAsync();

        /// <summary>
        /// Fetches messages from the given queue via the RabbitMQ Management API.
        /// When <paramref name="consume"/> is false (default), uses ack_requeue_true so messages remain in the queue.
        /// When <paramref name="consume"/> is true, uses ack_requeue_false to acknowledge and remove them.
        /// </summary>
        Task<List<QueueErrorMessageDto>> GetErrorQueueMessagesAsync(string queueName, int count = 100, bool consume = false);

        /// <summary>
        /// Purges all messages from the given queue (DELETE /queues/{vhost}/{queue}/contents).
        /// </summary>
        Task<bool> PurgeQueueAsync(string queueName);
    }
}
