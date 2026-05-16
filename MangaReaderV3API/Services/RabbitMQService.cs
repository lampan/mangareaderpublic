using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

using MangaReaderAPI.Services.Interfaces;

namespace MangaReaderAPI.Services;

public class RabbitMQService : IRabbitMQService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<RabbitMQService> _logger;

    public RabbitMQService(HttpClient httpClient, ILogger<RabbitMQService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<List<QueueInfo>> GetQueuesAsync()
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<List<QueueInfo>>("queues") ?? new List<QueueInfo>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch RabbitMQ queues");
            return new List<QueueInfo>();
        }
    }

    public async Task<List<NodeInfo>> GetNodesAsync()
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<List<NodeInfo>>("nodes") ?? new List<NodeInfo>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch RabbitMQ nodes");
            return new List<NodeInfo>();
        }
    }

    public async Task<List<QueueErrorMessageDto>> GetErrorQueueMessagesAsync(string queueName, int count = 100, bool consume = false)
    {
        try
        {
            // ack_requeue_false removes messages from the queue; ack_requeue_true leaves them (peek)
            var ackmode = consume ? "ack_requeue_false" : "ack_requeue_true";
            var body = new { count, ackmode, encoding = "auto" };
            var response = await _httpClient.PostAsJsonAsync($"queues/%2F/{queueName}/get", body);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("RabbitMQ Management API returned {Status} for queue {Queue}", response.StatusCode, queueName);
                return [];
            }

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            var messages = new List<QueueErrorMessageDto>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var dto = new QueueErrorMessageDto();

                // Parse fault headers added by MassTransit
                if (item.TryGetProperty("properties", out var props) &&
                    props.TryGetProperty("headers", out var headers))
                {
                    dto.ErrorType = GetHeaderString(headers, "MT-Fault-ExceptionType") ?? string.Empty;
                    dto.ErrorMessage = GetHeaderString(headers, "MT-Fault-Message") ?? string.Empty;
                    var tsStr = GetHeaderString(headers, "MT-Fault-Timestamp");
                    if (tsStr != null && DateTimeOffset.TryParse(tsStr, out var ts))
                        dto.FailedAt = ts;
                }

                // Parse MassTransit JSON envelope payload for message content
                if (item.TryGetProperty("payload", out var payloadEl) && payloadEl.ValueKind == JsonValueKind.String)
                {
                    try
                    {
                        using var payloadDoc = JsonDocument.Parse(payloadEl.GetString()!);
                        var root = payloadDoc.RootElement;

                        if (root.TryGetProperty("message", out var msg))
                        {
                            if (msg.TryGetProperty("mangaId", out var mid)) dto.MangaId = mid.GetInt32();
                            if (msg.TryGetProperty("mangaTitle", out var title)) dto.MangaTitle = title.GetString() ?? string.Empty;
                        }

                        // Use sentTime as fallback for FailedAt when fault headers are absent
                        if (dto.FailedAt == null && root.TryGetProperty("sentTime", out var sent) &&
                            DateTimeOffset.TryParse(sent.GetString(), out var sentTime))
                        {
                            dto.FailedAt = sentTime;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogDebug(ex, "Failed to parse error queue payload for {Queue}", queueName);
                    }
                }

                messages.Add(dto);
            }

            return messages;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get error queue messages for {Queue}", queueName);
            return [];
        }
    }

    public async Task<bool> PurgeQueueAsync(string queueName)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"queues/%2F/{queueName}/contents");
            if (!response.IsSuccessStatusCode)
                _logger.LogWarning("Failed to purge queue {Queue}: {Status}", queueName, response.StatusCode);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to purge queue {Queue}", queueName);
            return false;
        }
    }

    private static string? GetHeaderString(JsonElement headers, string key)
    {
        if (!headers.TryGetProperty(key, out var val)) return null;
        return val.ValueKind == JsonValueKind.String ? val.GetString() : val.ToString();
    }
}

public class QueueInfo
{
    public string Name { get; set; } = string.Empty;
    public int Messages { get; set; }
    public int Messages_Ready { get; set; }
    public int Messages_Unacknowledged { get; set; }
    public int Consumers { get; set; }
    public string State { get; set; } = string.Empty;
    public MessageStats? Message_Stats { get; set; }
}

public class MessageStats
{
    public RateDetail? Publish_Details { get; set; }
    public RateDetail? Deliver_Get_Details { get; set; }
}

public class RateDetail
{
    public double Rate { get; set; }
}

public class NodeInfo
{
    public string Name { get; set; } = string.Empty;
    public bool Running { get; set; }
    public long Mem_Used { get; set; }
    public long Disk_Free { get; set; }
}

public class QueueErrorMessageDto
{
    public int MangaId { get; set; }
    public string MangaTitle { get; set; } = string.Empty;
    public string ErrorType { get; set; } = string.Empty;
    public string ErrorMessage { get; set; } = string.Empty;
    public DateTimeOffset? FailedAt { get; set; }
}
