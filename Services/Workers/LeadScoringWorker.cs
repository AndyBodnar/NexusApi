using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.Models;
using DevApi.Services.Llm;
using DevApi.Hubs;
using Microsoft.AspNetCore.SignalR;
using System.Text.Json;

namespace DevApi.Services.Workers;

/// <summary>
/// Background worker that periodically scores/re-scores leads using AI
/// Helps qualify leads automatically for campaigns
/// </summary>
public class LeadScoringWorker : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<LeadScoringWorker> _logger;
    private readonly IHubContext<DashboardHub> _dashboardHub;

    private static readonly TimeSpan ScoringInterval = TimeSpan.FromMinutes(5);
    private const int BatchSize = 20;

    public LeadScoringWorker(
        IServiceProvider services,
        ILogger<LeadScoringWorker> logger,
        IHubContext<DashboardHub> dashboardHub)
    {
        _services = services;
        _logger = logger;
        _dashboardHub = dashboardHub;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Lead Scoring Worker started");

        // Initial delay to let other services start
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ScoreUnscoredLeadsAsync(stoppingToken);
                await RescorelStaleLeadsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in Lead Scoring Worker loop");
            }

            await Task.Delay(ScoringInterval, stoppingToken);
        }

        _logger.LogInformation("Lead Scoring Worker stopped");
    }

    /// <summary>
    /// Score leads that have never been scored
    /// </summary>
    private async Task ScoreUnscoredLeadsAsync(CancellationToken stoppingToken)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var llm = scope.ServiceProvider.GetRequiredService<LlmRouterService>();

        // Get unscored leads (never scored or score is 0)
        var unscoredLeads = await db.Leads
            .Where(l => l.Score == 0 || l.ScoredAt == null)
            .OrderBy(l => l.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(stoppingToken);

        if (unscoredLeads.Count == 0)
        {
            _logger.LogDebug("No unscored leads found");
            return;
        }

        _logger.LogInformation("Scoring {Count} unscored leads", unscoredLeads.Count);

        foreach (var lead in unscoredLeads)
        {
            if (stoppingToken.IsCancellationRequested) break;

            try
            {
                var score = await ScoreLeadAsync(lead, llm);
                lead.Score = score.Score;
                lead.ScoreReason = score.Reasoning;
                lead.ScoredAt = DateTime.UtcNow;

                _logger.LogDebug("Scored lead {LeadId}: {Score}", lead.Id, score.Score);

                // Notify dashboard
                await NotifyLeadScoredAsync(lead);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to score lead {LeadId}", lead.Id);
            }
        }

        await db.SaveChangesAsync(stoppingToken);
    }

    /// <summary>
    /// Re-score leads that were scored more than 7 days ago
    /// </summary>
    private async Task RescorelStaleLeadsAsync(CancellationToken stoppingToken)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var llm = scope.ServiceProvider.GetRequiredService<LlmRouterService>();

        var staleDate = DateTime.UtcNow.AddDays(-7);

        var staleLeads = await db.Leads
            .Where(l => l.Score > 0 && l.ScoredAt < staleDate)
            .OrderBy(l => l.ScoredAt)
            .Take(BatchSize / 2) // Lower priority than unscored
            .ToListAsync(stoppingToken);

        if (staleLeads.Count == 0)
        {
            return;
        }

        _logger.LogDebug("Re-scoring {Count} stale leads", staleLeads.Count);

        foreach (var lead in staleLeads)
        {
            if (stoppingToken.IsCancellationRequested) break;

            try
            {
                var previousScore = lead.Score;
                var score = await ScoreLeadAsync(lead, llm);

                lead.Score = score.Score;
                lead.ScoreReason = score.Reasoning;
                lead.ScoredAt = DateTime.UtcNow;

                // Log significant score changes
                if (Math.Abs(previousScore - score.Score) > 10)
                {
                    _logger.LogInformation(
                        "Lead {LeadId} score changed significantly: {OldScore} -> {NewScore}",
                        lead.Id, previousScore, score.Score);
                }

                await NotifyLeadScoredAsync(lead);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to re-score lead {LeadId}", lead.Id);
            }
        }

        await db.SaveChangesAsync(stoppingToken);
    }

    /// <summary>
    /// Score a single lead using AI
    /// </summary>
    private async Task<LeadScoreResult> ScoreLeadAsync(AgentLead lead, LlmRouterService llm)
    {
        var prompt = $@"You are a lead qualification expert. Score this sales lead from 0-100 based on their likelihood to convert and fit for B2B SaaS products.

Lead Information:
- Name: {lead.Name}
- Company: {lead.Company}
- Title: {lead.Title}
- Industry: {lead.Industry ?? "Unknown"}
- Company Size: {lead.CompanySize ?? "Unknown"}
- Website: {lead.Website ?? "Not provided"}
- Source: {lead.Source ?? "Unknown"}
- Status: {lead.Status}

Scoring Criteria:
- 80-100: Hot lead - Decision maker at ideal company profile
- 60-79: Warm lead - Good fit, may need nurturing
- 40-59: Lukewarm - Some potential, needs qualification
- 20-39: Cool lead - Limited fit or authority
- 0-19: Cold - Poor fit or unqualified

Respond ONLY with valid JSON:
{{
  ""score"": <number 0-100>,
  ""reasoning"": ""<2-3 sentence explanation>""
}}";

        try
        {
            var response = await llm.CompleteAsync(null, new LlmRequest
            {
                Messages = new List<LlmMessage>
                {
                    new() { Role = "user", Content = prompt }
                },
                MaxTokens = 200,
                Temperature = 0.3f
            });

            if (string.IsNullOrEmpty(response.Content))
            {
                return new LeadScoreResult { Score = 50, Reasoning = "Unable to score - no AI response" };
            }

            // Parse JSON response
            var result = JsonSerializer.Deserialize<LeadScoreResult>(
                response.Content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            return result ?? new LeadScoreResult { Score = 50, Reasoning = "Unable to parse AI response" };
        }
        catch (JsonException)
        {
            return new LeadScoreResult { Score = 50, Reasoning = "Unable to parse AI response" };
        }
    }

    /// <summary>
    /// Notify dashboard of lead score update
    /// </summary>
    private async Task NotifyLeadScoredAsync(AgentLead lead)
    {
        try
        {
            await _dashboardHub.Clients.Group($"lead:{lead.Id}").SendAsync(
                "LeadScored",
                new
                {
                    leadId = lead.Id,
                    score = lead.Score,
                    reason = lead.ScoreReason,
                    scoredAt = lead.ScoredAt
                });

            // Also notify campaign group if lead belongs to one
            if (!string.IsNullOrEmpty(lead.CampaignId))
            {
                await _dashboardHub.Clients.Group($"campaign:{lead.CampaignId}").SendAsync(
                    "LeadUpdated",
                    new
                    {
                        leadId = lead.Id,
                        score = lead.Score,
                        status = lead.Status
                    });
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send lead score notification");
        }
    }
}

public class LeadScoreResult
{
    public int Score { get; set; }
    public string Reasoning { get; set; } = "";
}
