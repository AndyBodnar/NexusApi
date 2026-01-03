using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using DevApi.Services;
using DevApi.Models;

namespace DevApi.Controllers;

/// <summary>
/// Manages background jobs including creation, monitoring, cancellation, and retries.
/// </summary>
[ApiController]
[Route("api/jobs")]
[Authorize]
public class JobsController : ControllerBase
{
    private readonly IJobService _jobService;
    private readonly ILogger<JobsController> _logger;

    public JobsController(
        IJobService jobService,
        ILogger<JobsController> logger)
    {
        _jobService = jobService;
        _logger = logger;
    }

    /// <summary>
    /// Get all jobs for an app
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<Job>>> GetJobs(
        [FromQuery] string appId,
        [FromQuery] JobStatus? status = null,
        [FromQuery] string? type = null,
        [FromQuery] int limit = 50)
    {
        if (string.IsNullOrEmpty(appId))
        {
            return BadRequest(new { error = "appId is required" });
        }

        var jobs = await _jobService.GetJobsAsync(appId, status, type, limit);
        return jobs;
    }

    /// <summary>
    /// Get a single job by ID
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<Job>> GetJob(string id)
    {
        var job = await _jobService.GetJobAsync(id);
        if (job == null)
        {
            return NotFound(new { error = "Job not found" });
        }
        return job;
    }

    /// <summary>
    /// Create a new job
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<Job>> CreateJob([FromBody] CreateJobRequest request)
    {
        if (string.IsNullOrEmpty(request.AppId))
        {
            return BadRequest(new { error = "appId is required" });
        }

        if (string.IsNullOrEmpty(request.Type))
        {
            return BadRequest(new { error = "type is required" });
        }

        if (string.IsNullOrEmpty(request.Name))
        {
            return BadRequest(new { error = "name is required" });
        }

        var job = await _jobService.CreateJobAsync(request);
        _logger.LogInformation("Created job {JobId} of type {Type} for app {AppId}", job.Id, request.Type, request.AppId);
        return CreatedAtAction(nameof(GetJob), new { id = job.Id }, job);
    }

    /// <summary>
    /// Update a job
    /// </summary>
    [HttpPut("{id}")]
    public async Task<ActionResult<Job>> UpdateJob(string id, [FromBody] UpdateJobRequest request)
    {
        var job = await _jobService.UpdateJobAsync(id, request);
        if (job == null)
        {
            return NotFound(new { error = "Job not found" });
        }
        return job;
    }

    /// <summary>
    /// Cancel a job
    /// </summary>
    [HttpPost("{id}/cancel")]
    public async Task<ActionResult> CancelJob(string id)
    {
        var success = await _jobService.CancelJobAsync(id);
        if (!success)
        {
            _logger.LogWarning("Failed to cancel job {JobId} - job may be completed or not found", id);
            return BadRequest(new { error = "Cannot cancel this job - it may be completed or not found" });
        }
        _logger.LogInformation("Cancelled job {JobId}", id);
        return Ok(new { message = "Job cancelled successfully" });
    }

    /// <summary>
    /// Retry a failed job
    /// </summary>
    [HttpPost("{id}/retry")]
    public async Task<ActionResult> RetryJob(string id)
    {
        var success = await _jobService.RetryJobAsync(id);
        if (!success)
        {
            _logger.LogWarning("Failed to retry job {JobId} - job may not be failed or has exceeded max retries", id);
            return BadRequest(new { error = "Cannot retry this job - it may not be failed or has exceeded max retries" });
        }
        _logger.LogInformation("Queued job {JobId} for retry", id);
        return Ok(new { message = "Job queued for retry" });
    }

    /// <summary>
    /// Delete a job (only completed, cancelled, or failed jobs)
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<ActionResult> DeleteJob(string id)
    {
        var job = await _jobService.GetJobAsync(id);
        if (job == null)
        {
            return NotFound(new { error = "Job not found" });
        }

        // Only allow deletion of terminal state jobs
        if (job.Status == JobStatus.Pending || job.Status == JobStatus.Running)
        {
            return BadRequest(new { error = "Cannot delete a pending or running job. Cancel it first." });
        }

        var success = await _jobService.DeleteJobAsync(id);
        if (!success)
        {
            _logger.LogWarning("Failed to delete job {JobId}", id);
            return BadRequest(new { error = "Failed to delete job" });
        }

        _logger.LogInformation("Deleted job {JobId}", id);
        return Ok(new { message = "Job deleted successfully" });
    }

    /// <summary>
    /// Get job statistics
    /// </summary>
    [HttpGet("stats")]
    public async Task<ActionResult<JobStats>> GetJobStats([FromQuery] string appId)
    {
        if (string.IsNullOrEmpty(appId))
        {
            return BadRequest(new { error = "appId is required" });
        }

        var stats = await _jobService.GetJobStatsAsync(appId);
        return stats;
    }

    /// <summary>
    /// Get available job types
    /// </summary>
    [HttpGet("types")]
    public ActionResult<List<JobTypeInfo>> GetJobTypes()
    {
        return new List<JobTypeInfo>
        {
            new() { Key = "scrape", Name = "Web Scrape", Description = "Scrape leads from websites" },
            new() { Key = "import", Name = "CSV Import", Description = "Import leads from CSV file" },
            new() { Key = "export", Name = "Export Data", Description = "Export data to CSV or JSON" },
            new() { Key = "email_blast", Name = "Email Blast", Description = "Send bulk email campaign" },
            new() { Key = "lead_scoring", Name = "Lead Scoring", Description = "AI-powered lead qualification" },
            new() { Key = "report_generation", Name = "Report Generation", Description = "Generate analytics reports" },
            new() { Key = "linkedin_outreach", Name = "LinkedIn Outreach", Description = "Automated LinkedIn messaging" },
            new() { Key = "data_enrichment", Name = "Data Enrichment", Description = "Enrich lead data from external sources" }
        };
    }

    /// <summary>
    /// Bulk cancel jobs
    /// </summary>
    [HttpPost("bulk-cancel")]
    public async Task<ActionResult<BulkOperationResult>> BulkCancelJobs([FromBody] BulkJobsRequest request)
    {
        if (request.JobIds == null || request.JobIds.Count == 0)
        {
            return BadRequest(new { error = "jobIds is required" });
        }

        var results = new BulkOperationResult();
        foreach (var jobId in request.JobIds)
        {
            var success = await _jobService.CancelJobAsync(jobId);
            if (success)
            {
                results.SuccessCount++;
            }
            else
            {
                results.FailureCount++;
                results.FailedIds.Add(jobId);
            }
        }

        _logger.LogInformation("Bulk cancel: {SuccessCount} succeeded, {FailureCount} failed",
            results.SuccessCount, results.FailureCount);
        return results;
    }
}

// DTOs
public class JobTypeInfo
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
}

public class BulkJobsRequest
{
    public List<string> JobIds { get; set; } = new();
}

public class BulkOperationResult
{
    public int SuccessCount { get; set; }
    public int FailureCount { get; set; }
    public List<string> FailedIds { get; set; } = new();
}
