using Microsoft.EntityFrameworkCore;
using DevApi.Models;

namespace DevApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<App> Apps => Set<App>();
    public DbSet<SuperAdmin> SuperAdmins => Set<SuperAdmin>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<AgentCampaign> Campaigns => Set<AgentCampaign>();
    public DbSet<AgentLead> Leads => Set<AgentLead>();
    public DbSet<AgentPersona> Personas => Set<AgentPersona>();
    public DbSet<AgentTeam> Teams => Set<AgentTeam>();
    public DbSet<EmailAccount> EmailAccounts => Set<EmailAccount>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<LlmProvider> LlmProviders => Set<LlmProvider>();
    public DbSet<LlmUsageLog> LlmUsageLogs => Set<LlmUsageLog>();
    public DbSet<PromptTemplate> PromptTemplates => Set<PromptTemplate>();
    public DbSet<CampaignAutomation> CampaignAutomations => Set<CampaignAutomation>();
    public DbSet<AutomationAction> AutomationActions => Set<AutomationAction>();
    public DbSet<BotConversation> BotConversations => Set<BotConversation>();
    public DbSet<BotMessage> BotMessages => Set<BotMessage>();
    public DbSet<EmailLog> EmailLogs => Set<EmailLog>();
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();
    public DbSet<TokenBlacklist> TokenBlacklist => Set<TokenBlacklist>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // App relationships
        modelBuilder.Entity<App>()
            .HasMany(a => a.Users)
            .WithOne(u => u.App)
            .HasForeignKey(u => u.AppId);

        modelBuilder.Entity<App>()
            .HasMany(a => a.ApiKeys)
            .WithOne(k => k.App)
            .HasForeignKey(k => k.AppId);

        modelBuilder.Entity<App>()
            .HasMany(a => a.Campaigns)
            .WithOne(c => c.App)
            .HasForeignKey(c => c.AppId);

        modelBuilder.Entity<App>()
            .HasMany(a => a.EmailAccounts)
            .WithOne(e => e.App)
            .HasForeignKey(e => e.AppId);

        // Campaign -> Leads
        modelBuilder.Entity<AgentCampaign>()
            .HasMany(c => c.Leads)
            .WithOne(l => l.Campaign)
            .HasForeignKey(l => l.CampaignId);

        // Team -> Personas
        modelBuilder.Entity<AgentTeam>()
            .HasMany(t => t.Members)
            .WithOne(p => p.Team)
            .HasForeignKey(p => p.TeamId);

        // Persona -> Leads
        modelBuilder.Entity<AgentPersona>()
            .HasMany(p => p.Leads)
            .WithOne(l => l.Persona)
            .HasForeignKey(l => l.PersonaId);

        // LLM Provider relationships
        modelBuilder.Entity<LlmProvider>()
            .HasOne(p => p.App)
            .WithMany()
            .HasForeignKey(p => p.AppId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<LlmProvider>()
            .HasMany(p => p.UsageLogs)
            .WithOne(l => l.Provider)
            .HasForeignKey(l => l.ProviderId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<LlmUsageLog>()
            .HasOne(l => l.App)
            .WithMany()
            .HasForeignKey(l => l.AppId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<PromptTemplate>()
            .HasOne(t => t.App)
            .WithMany()
            .HasForeignKey(t => t.AppId)
            .OnDelete(DeleteBehavior.Cascade);

        // Campaign Automation relationships
        modelBuilder.Entity<CampaignAutomation>()
            .HasOne(a => a.Campaign)
            .WithMany()
            .HasForeignKey(a => a.CampaignId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<AutomationAction>()
            .HasOne(a => a.Campaign)
            .WithMany()
            .HasForeignKey(a => a.CampaignId)
            .OnDelete(DeleteBehavior.Cascade);

        // Indexes
        modelBuilder.Entity<App>().HasIndex(a => a.Slug).IsUnique();
        modelBuilder.Entity<AppUser>().HasIndex(u => new { u.AppId, u.Email }).IsUnique();
        modelBuilder.Entity<SuperAdmin>().HasIndex(a => a.Email).IsUnique();
        modelBuilder.Entity<LlmProvider>().HasIndex(p => new { p.AppId, p.ProviderType });
        modelBuilder.Entity<LlmUsageLog>().HasIndex(l => l.CreatedAt);
        modelBuilder.Entity<PromptTemplate>().HasIndex(t => new { t.AppId, t.Type });
        modelBuilder.Entity<CampaignAutomation>().HasIndex(a => a.CampaignId).IsUnique();
        modelBuilder.Entity<AutomationAction>().HasIndex(a => a.CampaignId);
        modelBuilder.Entity<AutomationAction>().HasIndex(a => new { a.Status, a.ScheduledAt });

        // Bot Conversation relationships
        modelBuilder.Entity<BotConversation>()
            .HasOne(c => c.App)
            .WithMany()
            .HasForeignKey(c => c.AppId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BotConversation>()
            .HasOne(c => c.Persona)
            .WithMany()
            .HasForeignKey(c => c.PersonaId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<BotConversation>()
            .HasMany(c => c.Messages)
            .WithOne(m => m.Conversation)
            .HasForeignKey(m => m.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BotConversation>().HasIndex(c => c.UserId);
        modelBuilder.Entity<BotConversation>().HasIndex(c => c.AppId);
        modelBuilder.Entity<BotMessage>().HasIndex(m => m.ConversationId);

        // Email Log relationships
        modelBuilder.Entity<EmailLog>()
            .HasOne(l => l.EmailAccount)
            .WithMany()
            .HasForeignKey(l => l.EmailAccountId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<EmailLog>()
            .HasOne(l => l.Persona)
            .WithMany()
            .HasForeignKey(l => l.PersonaId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<EmailLog>()
            .HasOne(l => l.Lead)
            .WithMany()
            .HasForeignKey(l => l.LeadId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<EmailLog>()
            .HasOne(l => l.Campaign)
            .WithMany()
            .HasForeignKey(l => l.CampaignId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<EmailLog>().HasIndex(l => l.EmailAccountId);
        modelBuilder.Entity<EmailLog>().HasIndex(l => l.SentAt);
        modelBuilder.Entity<EmailLog>().HasIndex(l => l.LeadId);

        // Email Template relationships
        modelBuilder.Entity<EmailTemplate>()
            .HasOne(t => t.App)
            .WithMany()
            .HasForeignKey(t => t.AppId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<EmailTemplate>()
            .HasOne(t => t.Campaign)
            .WithMany()
            .HasForeignKey(t => t.CampaignId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<EmailTemplate>().HasIndex(t => t.AppId);
        modelBuilder.Entity<EmailTemplate>().HasIndex(t => new { t.AppId, t.Category });

        // Job relationships
        modelBuilder.Entity<Job>()
            .HasOne(j => j.App)
            .WithMany()
            .HasForeignKey(j => j.AppId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Job>()
            .HasOne(j => j.Campaign)
            .WithMany()
            .HasForeignKey(j => j.CampaignId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Job>().HasIndex(j => j.AppId);
        modelBuilder.Entity<Job>().HasIndex(j => j.Status);
        modelBuilder.Entity<Job>().HasIndex(j => new { j.Status, j.ScheduledAt });

        // Password Reset indexes
        modelBuilder.Entity<PasswordReset>().HasIndex(r => r.Token).IsUnique();
        modelBuilder.Entity<PasswordReset>().HasIndex(r => r.Email);
        modelBuilder.Entity<PasswordReset>().HasIndex(r => r.AppId);
    }
}
