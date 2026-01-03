using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace DevApi.Services;

/// <summary>
/// Service for managing background jobs with real-time progress updates
/// </summary>
public interface IJobService
{
    Task<List<Job>> GetJobsAsync(string appId, JobStatus? status = null, string? type = null, int limit = 50);
    Task<Job?> GetJobAsync(string id);
    Task<Job> CreateJobAsync(CreateJobRequest request);
    Task<Job?> UpdateJobAsync(string id, UpdateJobRequest request);
    Task<bool> CancelJobAsync(string id);
    Task<bool> RetryJobAsync(string id);
    Task<bool> DeleteJobAsync(string id);
    Task UpdateProgressAsync(string jobId, int progress, string? currentStep = null);
    Task CompleteJobAsync(string jobId, string? outputData = null, string? resultUrl = null);
    Task FailJobAsync(string jobId, string errorMessage, string? errorDetails = null);
    Task<JobStats> GetJobStatsAsync(string appId);
}

public class JobService : IJobService
{
    private readonly AppDbContext _db;
    private readonly IHubContext<DashboardHub> _dashboardHub;
    private readonly ILogger<JobService> _logger;

    public JobService(
        AppDbContext db,
        IHubContext<DashboardHub> dashboardHub,
        ILogger<JobService> logger)
    {
        _db = db;
        _dashboardHub = dashboardHub;
        _logger = logger;
    }

    public async Task<List<Job>> GetJobsAsync(string appId, JobStatus? status = null, string? type = null, int limit = 50)
    {
        var query = _db.Jobs.Where(j => j.AppId == appId);

        if (status.HasValue)
        {
            query = query.Where(j => j.Status == status.Value);
        }

        if (!string.IsNullOrEmpty(type))
        {
            query = query.Where(j => j.Type == type);
        }

        return await query
            .AsNoTracking()
            .OrderByDescending(j => j.CreatedAt)
            .Take(limit)
            .ToListAsync();
    }

    public async Task<Job?> GetJobAsync(string id)
    {
        return await _db.Jobs.FindAsync(id);
    }

    public async Task<Job> CreateJobAsync(CreateJobRequest request)
    {
        var job = new Job
        {
            AppId = request.AppId,
            UserId = request.UserId,
            CampaignId = request.CampaignId,
            Type = request.Type,
            Name = request.Name,
            Description = request.Description,
            InputData = request.InputData,
            TotalItems = request.TotalItems,
            MaxRetries = request.MaxRetries ?? 3,
            Priority = request.Priority ?? JobPriority.Normal,
            ScheduledAt = request.ScheduledAt,
            Status = request.ScheduledAt.HasValue ? JobStatus.Queued : JobStatus.Pending
        };

        _db.Jobs.Add(job);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Created job {JobId} of type {JobType} for app {AppId}", job.Id, job.Type, request.AppId);

        await NotifyJobCreatedAsync(job);
        return job;
    }

    public async Task<Job?> UpdateJobAsync(string id, UpdateJobRequest request)
    {
        var job = await _db.Jobs.FindAsync(id);
        if (job == null) return null;

        if (request.Name != null) job.Name = request.Name;
        if (request.Description != null) job.Description = request.Description;
        if (request.Priority.HasValue) job.Priority = request.Priority.Value;
        if (request.ScheduledAt.HasValue) job.ScheduledAt = request.ScheduledAt;

        await _db.SaveChangesAsync();
        await NotifyJobUpdatedAsync(job);

        return job;
    }

    public async Task<bool> CancelJobAsync(string id)
    {
        var job = await _db.Jobs.FindAsync(id);
        if (job == null) return false;

        if (job.Status == JobStatus.Completed || job.Status == JobStatus.Failed)
        {
            return false;
        }

        job.Status = JobStatus.Cancelled;
        job.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        _logger.LogInformation("Cancelled job {JobId}", id);
        await NotifyJobUpdatedAsync(job);

        return true;
    }

    public async Task<bool> RetryJobAsync(string id)
    {
        var job = await _db.Jobs.FindAsync(id);
        if (job == null) return false;

        if (job.Status != JobStatus.Failed && job.Status != JobStatus.Cancelled)
        {
            return false;
        }

        if (job.RetryCount >= job.MaxRetries)
        {
            _logger.LogWarning("Job {JobId} has exceeded max retries ({MaxRetries})", id, job.MaxRetries);
            return false;
        }

        job.Status = JobStatus.Pending;
        job.RetryCount++;
        job.Progress = 0;
        job.ErrorMessage = null;
        job.ErrorDetails = null;
        job.StartedAt = null;
        job.CompletedAt = null;
        job.CurrentStep = null;

        await _db.SaveChangesAsync();

        _logger.LogInformation("Retrying job {JobId}, attempt {RetryCount}", id, job.RetryCount);
        await NotifyJobUpdatedAsync(job);

        return true;
    }

    public async Task<bool> DeleteJobAsync(string id)
    {
        var job = await _db.Jobs.FindAsync(id);
        if (job == null) return false;

        // Only allow deletion of terminal state jobs
        if (job.Status == JobStatus.Pending || job.Status == JobStatus.Running || job.Status == JobStatus.Queued)
        {
            return false;
        }

        _db.Jobs.Remove(job);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Deleted job {JobId}", id);
        return true;
    }

    public async Task UpdateProgressAsync(string jobId, int progress, string? currentStep = null)
    {
        var job = await _db.Jobs.FindAsync(jobId);
        if (job == null) return;

        if (job.Status == JobStatus.Pending)
        {
            job.Status = JobStatus.Running;
            job.StartedAt = DateTime.UtcNow;
        }

        job.Progress = Math.Clamp(progress, 0, 100);
        if (currentStep != null) job.CurrentStep = currentStep;

        await _db.SaveChangesAsync();
        await NotifyJobProgressAsync(job);
    }

    public async Task CompleteJobAsync(string jobId, string? outputData = null, string? resultUrl = null)
    {
        var job = await _db.Jobs.FindAsync(jobId);
        if (job == null) return;

        job.Status = JobStatus.Completed;
        job.Progress = 100;
        job.CompletedAt = DateTime.UtcNow;
        job.OutputData = outputData;
        job.ResultUrl = resultUrl;
        job.CurrentStep = "Completed";

        await _db.SaveChangesAsync();

        _logger.LogInformation("Completed job {JobId} with duration {DurationMs}ms", jobId, job.DurationMs);
        await NotifyJobUpdatedAsync(job);
    }

    public async Task FailJobAsync(string jobId, string errorMessage, string? errorDetails = null)
    {
        var job = await _db.Jobs.FindAsync(jobId);
        if (job == null) return;

        job.Status = JobStatus.Failed;
        job.CompletedAt = DateTime.UtcNow;
        job.ErrorMessage = errorMessage;
        job.ErrorDetails = errorDetails;

        await _db.SaveChangesAsync();

        _logger.LogError("Job {JobId} failed: {ErrorMessage}", jobId, errorMessage);
        await NotifyJobUpdatedAsync(job);
    }

    public async Task<JobStats> GetJobStatsAsync(string appId)
    {
        var now = DateTime.UtcNow;
        var todayStart = now.Date;
        var weekStart = todayStart.AddDays(-(int)todayStart.DayOfWeek);

        // Get completed jobs for duration calculation (client-side)
        var completedJobs = await _db.Jobs
            .AsNoTracking()
            .Where(j => j.AppId == appId && j.Status == JobStatus.Completed && j.CompletedAt != null && j.StartedAt != null)
            .Select(j => new { j.StartedAt, j.CompletedAt })
            .ToListAsync();

        var avgDuration = completedJobs.Count > 0
            ? completedJobs.Average(j => (j.CompletedAt!.Value - j.StartedAt!.Value).TotalMilliseconds)
            : 0;

        return new JobStats
        {
            TotalJobs = await _db.Jobs.CountAsync(j => j.AppId == appId),
            PendingJobs = await _db.Jobs.CountAsync(j => j.AppId == appId && j.Status == JobStatus.Pending),
            RunningJobs = await _db.Jobs.CountAsync(j => j.AppId == appId && j.Status == JobStatus.Running),
            CompletedToday = await _db.Jobs.CountAsync(j => j.AppId == appId && j.Status == JobStatus.Completed && j.CompletedAt >= todayStart),
            CompletedThisWeek = await _db.Jobs.CountAsync(j => j.AppId == appId && j.Status == JobStatus.Completed && j.CompletedAt >= weekStart),
            FailedToday = await _db.Jobs.CountAsync(j => j.AppId == appId && j.Status == JobStatus.Failed && j.CompletedAt >= todayStart),
            AverageDurationMs = avgDuration
        };
    }

    // Real-time notifications
    private async Task NotifyJobCreatedAsync(Job job)
    {
        await _dashboardHub.Clients.Group($"app:{job.AppId}").SendAsync("JobCreated", new
        {
            id = job.Id,
            type = job.Type,
            name = job.Name,
            status = job.Status.ToString(),
            priority = job.Priority.ToString(),
            createdAt = job.CreatedAt
        });
    }

    private async Task NotifyJobUpdatedAsync(Job job)
    {
        await _dashboardHub.Clients.Group($"app:{job.AppId}").SendAsync("JobUpdated", new
        {
            id = job.Id,
            status = job.Status.ToString(),
            progress = job.Progress,
            currentStep = job.CurrentStep,
            completedAt = job.CompletedAt,
            errorMessage = job.ErrorMessage
        });
    }

    private async Task NotifyJobProgressAsync(Job job)
    {
        await _dashboardHub.Clients.Group($"job:{job.Id}").SendAsync("JobProgress", new
        {
            id = job.Id,
            progress = job.Progress,
            currentStep = job.CurrentStep,
            processedItems = job.ProcessedItems,
            totalItems = job.TotalItems
        });
    }
}

// DTOs
public class CreateJobRequest
{
    public string AppId { get; set; } = "";
    public string? UserId { get; set; }
    public string? CampaignId { get; set; }
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? InputData { get; set; }
    public int TotalItems { get; set; } = 0;
    public int? MaxRetries { get; set; }
    public JobPriority? Priority { get; set; }
    public DateTime? ScheduledAt { get; set; }
}

public class UpdateJobRequest
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public JobPriority? Priority { get; set; }
    public DateTime? ScheduledAt { get; set; }
}

public class JobStats
{
    public int TotalJobs { get; set; }
    public int PendingJobs { get; set; }
    public int RunningJobs { get; set; }
    public int CompletedToday { get; set; }
    public int CompletedThisWeek { get; set; }
    public int FailedToday { get; set; }
    public double AverageDurationMs { get; set; }
}
