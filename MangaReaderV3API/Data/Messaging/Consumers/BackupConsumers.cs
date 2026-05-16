using MassTransit;
using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.SignalR;
using MangaReaderAPI.Hubs;

namespace MangaReaderAPI.Data.Messaging.Consumers
{
    public class CreateBackupConsumer : IConsumer<ICreateBackupJob>
    {
        private readonly IBackupService _backupService;
        private readonly ILogger<CreateBackupConsumer> _logger;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IPendingJobService _pendingJobService;
        private readonly IJobHistoryService _jobHistoryService;

        public CreateBackupConsumer(
            IBackupService backupService,
            ILogger<CreateBackupConsumer> logger,
            IHubContext<NotificationHub> hubContext,
            IPendingJobService pendingJobService,
            IJobHistoryService jobHistoryService)
        {
            _backupService = backupService;
            _logger = logger;
            _hubContext = hubContext;
            _pendingJobService = pendingJobService;
            _jobHistoryService = jobHistoryService;
        }

        public async Task Consume(ConsumeContext<ICreateBackupJob> context)
        {
            var jobId = context.Message.JobId;
            const string JobType = JobTypes.CreateBackup;
            _logger.LogInformation("Processing CreateBackupJob {JobId}", jobId);

            long historyId = 0;
            try
            {
                historyId = await _jobHistoryService.StartJobAsync(
                    "CreateBackup",
                    jobId: jobId,
                    jobType: JobType,
                    details: "Creating database backup");

                await _pendingJobService.StartJobAsync(JobType, jobId);
                var filePath = await _backupService.CreateBackupAsync();

                // Job completed successfully, remove from pending
                await _pendingJobService.RemovePendingJobAsync(JobType, jobId);
                await _jobHistoryService.CompleteJobAsync(historyId, details: $"Backup created: {filePath}");

                // Notify frontend specifically about completion with the file path
                await _hubContext.Clients.All.SendAsync("BackupCompleted", new { Success = true, FilePath = filePath });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing CreateBackupJob {JobId}", jobId);
                await _pendingJobService.FailJobAsync(JobType, jobId, ex.Message);
                if (historyId > 0)
                    await _jobHistoryService.FailJobAsync(historyId, ex.Message);
                await _hubContext.Clients.All.SendAsync("BackupCompleted", new { Success = false, Message = ex.Message });
            }
        }
    }

    public class RestoreBackupConsumer : IConsumer<IRestoreBackupJob>
    {
        private readonly IBackupService _backupService;
        private readonly ILogger<RestoreBackupConsumer> _logger;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IPendingJobService _pendingJobService;
        private readonly IJobHistoryService _jobHistoryService;

        public RestoreBackupConsumer(
            IBackupService backupService,
            ILogger<RestoreBackupConsumer> logger,
            IHubContext<NotificationHub> hubContext,
            IPendingJobService pendingJobService,
            IJobHistoryService jobHistoryService)
        {
            _backupService = backupService;
            _logger = logger;
            _hubContext = hubContext;
            _pendingJobService = pendingJobService;
            _jobHistoryService = jobHistoryService;
        }

        public async Task Consume(ConsumeContext<IRestoreBackupJob> context)
        {
            var jobId = context.Message.JobId;
            const string JobType = JobTypes.RestoreBackup;
            _logger.LogInformation("Processing RestoreBackupJob {JobId} from {FilePath}", jobId, context.Message.FilePath);

            long historyId = 0;
            try
            {
                historyId = await _jobHistoryService.StartJobAsync(
                    "RestoreBackup",
                    jobId: jobId,
                    jobType: JobType,
                    referenceId: context.Message.FilePath,
                    details: $"Restoring backup from: {System.IO.Path.GetFileName(context.Message.FilePath)}");

                await _pendingJobService.StartJobAsync(JobType, jobId);
                var result = await _backupService.RestoreBackupAsync(context.Message.FilePath);

                if (result.Success)
                {
                    await _pendingJobService.RemovePendingJobAsync(JobType, jobId);
                    await _jobHistoryService.CompleteJobAsync(historyId, details: $"Restore completed: {result.Message}");
                }
                else
                {
                    await _pendingJobService.FailJobAsync(JobType, jobId, result.Message);
                    await _jobHistoryService.FailJobAsync(historyId, result.Message);
                }

                await _hubContext.Clients.All.SendAsync("RestoreCompleted", result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing RestoreBackupJob {JobId}", jobId);
                await _pendingJobService.FailJobAsync(JobType, jobId, ex.Message);
                if (historyId > 0)
                    await _jobHistoryService.FailJobAsync(historyId, ex.Message);
                await _hubContext.Clients.All.SendAsync("RestoreCompleted", new { Success = false, Message = ex.Message });
            }
        }
    }

    public class ImportOldBackupConsumer : IConsumer<IImportOldBackupJob>
    {
        private readonly IBackupService _backupService;
        private readonly ILogger<ImportOldBackupConsumer> _logger;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IPendingJobService _pendingJobService;
        private readonly IJobHistoryService _jobHistoryService;

        public ImportOldBackupConsumer(
            IBackupService backupService,
            ILogger<ImportOldBackupConsumer> logger,
            IHubContext<NotificationHub> hubContext,
            IPendingJobService pendingJobService,
            IJobHistoryService jobHistoryService)
        {
            _backupService = backupService;
            _logger = logger;
            _hubContext = hubContext;
            _pendingJobService = pendingJobService;
            _jobHistoryService = jobHistoryService;
        }

        public async Task Consume(ConsumeContext<IImportOldBackupJob> context)
        {
            var jobId = context.Message.JobId;
            const string JobType = JobTypes.ImportOldBackup;
            _logger.LogInformation("Processing ImportOldBackupJob {JobId} from {FilePath}", jobId, context.Message.FilePath);

            long historyId = 0;
            try
            {
                historyId = await _jobHistoryService.StartJobAsync(
                    "ImportOldBackup",
                    jobId: jobId,
                    jobType: JobType,
                    referenceId: context.Message.FilePath,
                    details: $"Importing old backup from: {System.IO.Path.GetFileName(context.Message.FilePath)}");

                await _pendingJobService.StartJobAsync(JobType, jobId);
                var result = await _backupService.ImportFromOldBackupAsync(context.Message.FilePath);

                if (result.Success)
                {
                    await _pendingJobService.RemovePendingJobAsync(JobType, jobId);
                    await _jobHistoryService.CompleteJobAsync(historyId, details: $"Import completed: {result.Message}");
                }
                else
                {
                    await _pendingJobService.FailJobAsync(JobType, jobId, result.Message);
                    await _jobHistoryService.FailJobAsync(historyId, result.Message);
                }

                await _hubContext.Clients.All.SendAsync("ImportCompleted", result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing ImportOldBackupJob {JobId}", jobId);
                await _pendingJobService.FailJobAsync(JobType, jobId, ex.Message);
                if (historyId > 0)
                    await _jobHistoryService.FailJobAsync(historyId, ex.Message);
                await _hubContext.Clients.All.SendAsync("ImportCompleted", new { Success = false, Message = ex.Message });
            }
        }
    }
}
