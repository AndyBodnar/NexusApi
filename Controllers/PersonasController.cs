using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DevApi.Data;
using DevApi.DTOs;
using DevApi.Models;

namespace DevApi.Controllers;

[ApiController]
[Route("api/personas")]
[Authorize]
public class PersonasController : ControllerBase
{
    private readonly AppDbContext _db;

    public PersonasController(AppDbContext db)
    {
        _db = db;
    }

    #region Teams

    /// <summary>
    /// List all teams
    /// </summary>
    [HttpGet("teams")]
    public async Task<IActionResult> GetTeams()
    {
        var teams = await _db.Teams
            .AsNoTracking()
            .Include(t => t.Members)
            .Select(t => new TeamSummary(
                t.Id,
                t.Name,
                t.Description,
                t.MaxCapacity,
                t.Members.Count,
                t.CreatedAt
            ))
            .ToListAsync();

        return Ok(teams);
    }

    /// <summary>
    /// Get single team
    /// </summary>
    [HttpGet("teams/{id}")]
    public async Task<IActionResult> GetTeam(string id)
    {
        var team = await _db.Teams
            .AsNoTracking()
            .Include(t => t.Members)
            .FirstOrDefaultAsync(t => t.Id == id);

        if (team == null) return NotFound();

        return Ok(new TeamSummary(
            team.Id,
            team.Name,
            team.Description,
            team.MaxCapacity,
            team.Members.Count,
            team.CreatedAt
        ));
    }

    /// <summary>
    /// Create team
    /// </summary>
    [HttpPost("teams")]
    public async Task<IActionResult> CreateTeam([FromBody] CreateTeamRequest request)
    {
        var team = new AgentTeam
        {
            Name = request.Name,
            Description = request.Description,
            MaxCapacity = request.MaxCapacity
        };

        _db.Teams.Add(team);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetTeam), new { id = team.Id }, new TeamSummary(
            team.Id,
            team.Name,
            team.Description,
            team.MaxCapacity,
            0,
            team.CreatedAt
        ));
    }

    /// <summary>
    /// Update team
    /// </summary>
    [HttpPut("teams/{id}")]
    public async Task<IActionResult> UpdateTeam(string id, [FromBody] UpdateTeamRequest request)
    {
        var team = await _db.Teams.Include(t => t.Members).FirstOrDefaultAsync(t => t.Id == id);
        if (team == null) return NotFound();

        if (request.Name != null) team.Name = request.Name;
        if (request.Description != null) team.Description = request.Description;
        if (request.MaxCapacity.HasValue) team.MaxCapacity = request.MaxCapacity.Value;
        team.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return Ok(new TeamSummary(
            team.Id,
            team.Name,
            team.Description,
            team.MaxCapacity,
            team.Members.Count,
            team.CreatedAt
        ));
    }

    /// <summary>
    /// Delete team
    /// </summary>
    [HttpDelete("teams/{id}")]
    public async Task<IActionResult> DeleteTeam(string id)
    {
        var team = await _db.Teams.FindAsync(id);
        if (team == null) return NotFound();

        _db.Teams.Remove(team);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Get team members (personas)
    /// </summary>
    [HttpGet("teams/{id}/members")]
    public async Task<IActionResult> GetTeamMembers(string id)
    {
        var team = await _db.Teams.FindAsync(id);
        if (team == null) return NotFound();

        var members = await _db.Personas
            .AsNoTracking()
            .Where(p => p.TeamId == id)
            .Select(p => new PersonaSummary(
                p.Id,
                p.TeamId,
                p.Name,
                p.FirstName,
                p.LastName,
                p.Email,
                p.Title,
                p.Role,
                p.Tone,
                p.TotalInteractions,
                p.SuccessfulInteractions,
                p.CreatedAt
            ))
            .ToListAsync();

        return Ok(members);
    }

    #endregion

    #region Personas

    /// <summary>
    /// List all personas
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetPersonas(
        [FromQuery] string? teamId = null,
        [FromQuery] string? role = null,
        [FromQuery] bool? isActive = null)
    {
        var query = _db.Personas.AsNoTracking().Include(p => p.Team).AsQueryable();

        if (!string.IsNullOrEmpty(teamId))
            query = query.Where(p => p.TeamId == teamId);
        if (!string.IsNullOrEmpty(role))
            query = query.Where(p => p.Role == role);
        if (isActive.HasValue)
            query = query.Where(p => p.IsActive == isActive.Value);

        var personas = await query
            .OrderBy(p => p.Name)
            .Select(p => new PersonaDetail(
                p.Id,
                p.TeamId,
                p.Name,
                p.FirstName,
                p.LastName,
                p.Email,
                p.Phone,
                p.Title,
                p.Department,
                p.Role,
                p.Tone,
                p.Bio,
                p.Avatar,
                p.Timezone,
                p.WorkingHours,
                p.IsActive,
                p.TotalInteractions,
                p.SuccessfulInteractions,
                p.CreatedAt,
                p.Team != null ? new TeamSummary(
                    p.Team.Id,
                    p.Team.Name,
                    p.Team.Description,
                    p.Team.MaxCapacity,
                    0, // Not loading member count here
                    p.Team.CreatedAt
                ) : null
            ))
            .ToListAsync();

        return Ok(personas);
    }

    /// <summary>
    /// Get single persona
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetPersona(string id)
    {
        var persona = await _db.Personas
            .AsNoTracking()
            .Include(p => p.Team)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (persona == null) return NotFound();

        return Ok(new PersonaDetail(
            persona.Id,
            persona.TeamId,
            persona.Name,
            persona.FirstName,
            persona.LastName,
            persona.Email,
            persona.Phone,
            persona.Title,
            persona.Department,
            persona.Role,
            persona.Tone,
            persona.Bio,
            persona.Avatar,
            persona.Timezone,
            persona.WorkingHours,
            persona.IsActive,
            persona.TotalInteractions,
            persona.SuccessfulInteractions,
            persona.CreatedAt,
            persona.Team != null ? new TeamSummary(
                persona.Team.Id,
                persona.Team.Name,
                persona.Team.Description,
                persona.Team.MaxCapacity,
                0,
                persona.Team.CreatedAt
            ) : null
        ));
    }

    /// <summary>
    /// Create persona
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreatePersona([FromBody] CreatePersonaRequest request)
    {
        if (request.TeamId != null)
        {
            var team = await _db.Teams.FindAsync(request.TeamId);
            if (team == null)
                return BadRequest(new { error = "Team not found" });
        }

        var persona = new AgentPersona
        {
            TeamId = request.TeamId,
            Name = request.Name,
            FirstName = request.FirstName,
            LastName = request.LastName,
            Email = request.Email,
            Phone = request.Phone,
            Title = request.Title,
            Department = request.Department,
            Role = request.Role,
            Tone = request.Tone,
            Bio = request.Bio,
            Avatar = request.Avatar,
            Timezone = request.Timezone,
            WorkingHours = request.WorkingHours,
            IsActive = true
        };

        _db.Personas.Add(persona);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetPersona), new { id = persona.Id }, new PersonaSummary(
            persona.Id,
            persona.TeamId,
            persona.Name,
            persona.FirstName,
            persona.LastName,
            persona.Email,
            persona.Title,
            persona.Role,
            persona.Tone,
            persona.TotalInteractions,
            persona.SuccessfulInteractions,
            persona.CreatedAt
        ));
    }

    /// <summary>
    /// Update persona
    /// </summary>
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdatePersona(string id, [FromBody] UpdatePersonaRequest request)
    {
        var persona = await _db.Personas.FindAsync(id);
        if (persona == null) return NotFound();

        if (request.TeamId != null)
        {
            var team = await _db.Teams.FindAsync(request.TeamId);
            if (team == null)
                return BadRequest(new { error = "Team not found" });
            persona.TeamId = request.TeamId;
        }

        if (request.Name != null) persona.Name = request.Name;
        if (request.FirstName != null) persona.FirstName = request.FirstName;
        if (request.LastName != null) persona.LastName = request.LastName;
        if (request.Email != null) persona.Email = request.Email;
        if (request.Phone != null) persona.Phone = request.Phone;
        if (request.Title != null) persona.Title = request.Title;
        if (request.Department != null) persona.Department = request.Department;
        if (request.Role != null) persona.Role = request.Role;
        if (request.Tone != null) persona.Tone = request.Tone;
        if (request.Bio != null) persona.Bio = request.Bio;
        if (request.Avatar != null) persona.Avatar = request.Avatar;
        if (request.Timezone != null) persona.Timezone = request.Timezone;
        if (request.WorkingHours != null) persona.WorkingHours = request.WorkingHours;
        if (request.IsActive.HasValue) persona.IsActive = request.IsActive.Value;
        persona.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return Ok(new PersonaSummary(
            persona.Id,
            persona.TeamId,
            persona.Name,
            persona.FirstName,
            persona.LastName,
            persona.Email,
            persona.Title,
            persona.Role,
            persona.Tone,
            persona.TotalInteractions,
            persona.SuccessfulInteractions,
            persona.CreatedAt
        ));
    }

    /// <summary>
    /// Delete persona
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeletePersona(string id)
    {
        var persona = await _db.Personas.FindAsync(id);
        if (persona == null) return NotFound();

        _db.Personas.Remove(persona);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Get persona's assigned leads
    /// </summary>
    [HttpGet("{id}/leads")]
    public async Task<IActionResult> GetPersonaLeads(string id, [FromQuery] int page = 1, [FromQuery] int limit = 50)
    {
        var persona = await _db.Personas.FindAsync(id);
        if (persona == null) return NotFound();

        var query = _db.Leads.AsNoTracking().Where(l => l.PersonaId == id);
        var total = await query.CountAsync();
        var leads = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * limit)
            .Take(limit)
            .Select(l => new LeadSummary(
                l.Id,
                l.CampaignId,
                l.PersonaId,
                l.FirstName,
                l.LastName,
                l.Email,
                l.Phone,
                l.Company,
                l.Title,
                l.Location,
                l.LinkedInUrl,
                l.Status,
                l.Score,
                l.Source,
                l.EmailsSent,
                l.EmailsOpened,
                l.Replies,
                l.LastContactedAt,
                l.LastRepliedAt,
                l.Notes,
                l.Tags,
                l.CreatedAt,
                null
            ))
            .ToListAsync();

        return Ok(new { leads, total, page, limit });
    }

    #endregion
}
