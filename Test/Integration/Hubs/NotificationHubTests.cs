using System.Text.Json;
using System.Net;
using MangaReaderAPI.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit.Abstractions;

namespace Test.Integration.Hubs;

/// <summary>
/// Integration tests for the SignalR NotificationHub.
/// Tests verify that the hub endpoint is accessible and messages are correctly broadcast to connected clients.
/// </summary>
[Collection("PostgreSqlContainer")]
[Trait("Category", "Integration")]
public class NotificationHubTests : IntegrationTestBase
{
    public NotificationHubTests(ITestOutputHelper output, PostgreSqlContainerFixture fixture)
        : base(output, fixture)
    {
    }

    /// <summary>
    /// Creates a HubConnection configured to connect to the test server's NotificationHub.
    /// </summary>
    private HubConnection CreateHubConnection(bool asAdmin = true)
    {
        var serverUrl = Factory!.Server.BaseAddress;
        var hubUrl = new Uri(serverUrl, "/api/hub/notifications");

        return new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.HttpMessageHandlerFactory = _ => Factory.Server.CreateHandler();
                if (asAdmin)
                {
                    options.Headers.Add(TestAuthHandler.AdminAuthHeader, "true");
                }
            })
            .Build();
    }

    [Fact]
    public async Task Hub_Endpoint_ShouldRequireAuthentication()
    {
        // Arrange
        var response = await Client!.PostAsync("/api/hub/notifications/negotiate?negotiateVersion=1", null);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Hub_Endpoint_ShouldBeAccessible_ForAuthenticatedUser()
    {
        // Arrange
        using var adminClient = CreateAdminClient();

        // Act
        var response = await adminClient.PostAsync("/api/hub/notifications/negotiate?negotiateVersion=1", null);

        // Assert
        Assert.True(response.IsSuccessStatusCode, $"Hub negotiate endpoint returned {response.StatusCode}");
    }

    [Fact]
    public async Task Hub_ShouldAcceptWebSocketConnection()
    {
        // Arrange
        await using var connection = CreateHubConnection();

        // Act
        await connection.StartAsync();

        // Assert
        Assert.Equal(HubConnectionState.Connected, connection.State);
        Output.WriteLine("Successfully connected to NotificationHub");
    }

    [Fact]
    public async Task Hub_BackupProgress_ShouldBroadcastToClients()
    {
        // Arrange
        await using var connection = CreateHubConnection();
        var progressReceived = new TaskCompletionSource<(int Percent, string Message)>();

        connection.On<int, string>("BackupProgress", (percent, message) =>
        {
            progressReceived.TrySetResult((percent, message));
        });

        await connection.StartAsync();

        // Act - Send progress message via hub context
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("BackupProgress", 50, "Processing backup...");

        // Assert - Client should receive the message
        var (receivedPercent, receivedMessage) = await progressReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(50, receivedPercent);
        Assert.Equal("Processing backup...", receivedMessage);
        Output.WriteLine($"Received BackupProgress: {receivedPercent}% - {receivedMessage}");
    }

    [Fact]
    public async Task Hub_BackupCompleted_ShouldBroadcastToClients()
    {
        // Arrange
        await using var connection = CreateHubConnection();
        var completedReceived = new TaskCompletionSource<JsonElement>();

        connection.On<JsonElement>("BackupCompleted", response =>
        {
            completedReceived.TrySetResult(response);
        });

        await connection.StartAsync();

        // Act - Send completion message via hub context
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("BackupCompleted", new
        {
            Success = true,
            FilePath = "/tmp/backup_test.json"
        });

        // Assert
        var result = await completedReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.Equal("/tmp/backup_test.json", result.GetProperty("filePath").GetString());
        Output.WriteLine("Received BackupCompleted with success");
    }

    [Fact]
    public async Task Hub_BackupCompleted_ShouldBroadcastErrorToClients()
    {
        // Arrange
        await using var connection = CreateHubConnection();
        var completedReceived = new TaskCompletionSource<JsonElement>();

        connection.On<JsonElement>("BackupCompleted", response =>
        {
            completedReceived.TrySetResult(response);
        });

        await connection.StartAsync();

        // Act - Send error completion via hub context
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("BackupCompleted", new
        {
            Success = false,
            Message = "Backup failed due to disk space"
        });

        // Assert
        var result = await completedReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Equal("Backup failed due to disk space", result.GetProperty("message").GetString());
        Output.WriteLine("Received BackupCompleted with error");
    }

    [Fact]
    public async Task Hub_RestoreCompleted_ShouldBroadcastToClients()
    {
        // Arrange
        await using var connection = CreateHubConnection();
        var completedReceived = new TaskCompletionSource<JsonElement>();

        connection.On<JsonElement>("RestoreCompleted", result =>
        {
            completedReceived.TrySetResult(result);
        });

        await connection.StartAsync();

        // Act
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("RestoreCompleted", new
        {
            Success = true,
            Message = "Restore completed successfully",
            ProcessedCount = 100,
            SkippedCount = 5,
            ErrorCount = 0
        });

        // Assert
        var result = await completedReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.Equal("Restore completed successfully", result.GetProperty("message").GetString());
        Assert.Equal(100, result.GetProperty("processedCount").GetInt32());
        Output.WriteLine("Received RestoreCompleted with success");
    }

    [Fact]
    public async Task Hub_ImportCompleted_ShouldBroadcastToClients()
    {
        // Arrange
        await using var connection = CreateHubConnection();
        var completedReceived = new TaskCompletionSource<JsonElement>();

        connection.On<JsonElement>("ImportCompleted", result =>
        {
            completedReceived.TrySetResult(result);
        });

        await connection.StartAsync();

        // Act
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("ImportCompleted", new
        {
            Success = true,
            Message = "Import completed",
            ProcessedCount = 50,
            SkippedCount = 10,
            ErrorCount = 2,
            Errors = new[] { "Error 1", "Error 2" }
        });

        // Assert
        var result = await completedReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.Equal(50, result.GetProperty("processedCount").GetInt32());
        Assert.Equal(2, result.GetProperty("errors").GetArrayLength());
        Output.WriteLine("Received ImportCompleted with success");
    }

    [Fact]
    public async Task Hub_MultipleClients_ShouldAllReceiveMessages()
    {
        // Arrange - Create two client connections
        await using var connection1 = CreateHubConnection();
        await using var connection2 = CreateHubConnection();

        var client1Received = new TaskCompletionSource<int>();
        var client2Received = new TaskCompletionSource<int>();

        connection1.On<int, string>("BackupProgress", (percent, _) =>
        {
            client1Received.TrySetResult(percent);
        });

        connection2.On<int, string>("BackupProgress", (percent, _) =>
        {
            client2Received.TrySetResult(percent);
        });

        await connection1.StartAsync();
        await connection2.StartAsync();

        // Act - Broadcast message
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("BackupProgress", 75, "Almost done...");

        // Assert - Both clients should receive the message
        var percent1 = await client1Received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var percent2 = await client2Received.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(75, percent1);
        Assert.Equal(75, percent2);
        Output.WriteLine("Both clients received BackupProgress message");
    }

    [Fact]
    public async Task Hub_ClientDisconnect_ShouldNotAffectOthers()
    {
        // Arrange - Create two client connections
        await using var connection1 = CreateHubConnection();
        await using var connection2 = CreateHubConnection();

        var client2Received = new TaskCompletionSource<int>();

        connection2.On<int, string>("BackupProgress", (percent, _) =>
        {
            client2Received.TrySetResult(percent);
        });

        await connection1.StartAsync();
        await connection2.StartAsync();

        // Act - Disconnect first client
        await connection1.StopAsync();
        Assert.Equal(HubConnectionState.Disconnected, connection1.State);

        // Broadcast a message
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("BackupProgress", 100, "Complete!");

        // Assert - Second client should still receive the message
        var percent2 = await client2Received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(100, percent2);
        Output.WriteLine("Client 2 received message after client 1 disconnected");
    }

    [Fact]
    public async Task Hub_Connection_ShouldSupportReconnect()
    {
        // Arrange
        await using var connection = CreateHubConnection();
        var messageReceived = new TaskCompletionSource<int>();

        connection.On<int, string>("BackupProgress", (percent, _) =>
        {
            messageReceived.TrySetResult(percent);
        });

        // Act - Connect, disconnect, reconnect
        await connection.StartAsync();
        Assert.Equal(HubConnectionState.Connected, connection.State);

        await connection.StopAsync();
        Assert.Equal(HubConnectionState.Disconnected, connection.State);

        await connection.StartAsync();
        Assert.Equal(HubConnectionState.Connected, connection.State);

        // Send a message after reconnect
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("BackupProgress", 25, "Reconnected!");

        // Assert - Should receive message after reconnect
        var percent = await messageReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(25, percent);
        Output.WriteLine("Client received message after reconnection");
    }

    [Fact]
    public async Task Hub_ProgressSequence_ShouldBroadcastAllUpdates()
    {
        // Arrange
        await using var connection = CreateHubConnection();
        var progressUpdates = new List<int>();
        var allUpdatesReceived = new TaskCompletionSource<bool>();

        connection.On<int, string>("BackupProgress", (percent, _) =>
        {
            progressUpdates.Add(percent);
            if (percent >= 100)
            {
                allUpdatesReceived.TrySetResult(true);
            }
        });

        await connection.StartAsync();

        // Act - Send sequence of progress updates
        var hubContext = Factory!.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hubContext.Clients.All.SendAsync("BackupProgress", 0, "Starting...");
        await hubContext.Clients.All.SendAsync("BackupProgress", 25, "Processing...");
        await hubContext.Clients.All.SendAsync("BackupProgress", 50, "Halfway...");
        await hubContext.Clients.All.SendAsync("BackupProgress", 75, "Almost there...");
        await hubContext.Clients.All.SendAsync("BackupProgress", 100, "Complete!");

        // Assert - All progress updates should be received
        await allUpdatesReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(5, progressUpdates.Count);
        Assert.Equal([0, 25, 50, 75, 100], progressUpdates);
        Output.WriteLine($"Received all {progressUpdates.Count} progress updates");
    }
}
