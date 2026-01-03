using System.Security.Cryptography;
using DevApi.Models;

namespace DevApi.Data;

public static class SeedData
{
    public static async Task Initialize(AppDbContext db)
    {
        // Check if already seeded
        if (db.SuperAdmins.Any()) return;

        // Generate secure random passwords for seed data
        // These will be displayed in logs on first run - change immediately!
        var adminPassword = GenerateSecurePassword();
        var userPassword = GenerateSecurePassword();

        Console.WriteLine("=".PadRight(60, '='));
        Console.WriteLine("INITIAL SEED CREDENTIALS - CHANGE IMMEDIATELY!");
        Console.WriteLine("=".PadRight(60, '='));
        Console.WriteLine($"Super Admin Email: admin@devapi.io");
        Console.WriteLine($"Super Admin Password: {adminPassword}");
        Console.WriteLine($"Demo User Email: user@demo.local");
        Console.WriteLine($"Demo User Password: {userPassword}");
        Console.WriteLine("=".PadRight(60, '='));
        Console.WriteLine("WARNING: These credentials are shown only once!");
        Console.WriteLine("=".PadRight(60, '='));

        // Create Super Admin with generated password
        var admin = new SuperAdmin
        {
            Id = "admin-1",
            Email = "admin@devapi.io",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(adminPassword, 12),
            FirstName = "Super",
            LastName = "Admin",
            MustChangePassword = true // Force password change on first login
        };
        db.SuperAdmins.Add(admin);

        // Create Demo App
        var app = new App
        {
            Id = "app-1",
            Name = "Demo App",
            Slug = "demo",
            Description = "Demo application for testing",
            Status = "active"
        };
        db.Apps.Add(app);

        // Create App User with generated password
        var user = new AppUser
        {
            Id = "user-1",
            AppId = app.Id,
            Email = "user@demo.local",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(userPassword, 12),
            FirstName = "Demo",
            LastName = "User",
            Role = "admin",
            Status = "active",
            MustChangePassword = true // Force password change on first login
        };
        db.AppUsers.Add(user);

        // Create Teams
        var team1 = new AgentTeam { Id = "team-1", Name = "Sales Team Alpha", Description = "Primary outreach team", MaxCapacity = 50 };
        var team2 = new AgentTeam { Id = "team-2", Name = "Enterprise Squad", Description = "Enterprise deal specialists", MaxCapacity = 30 };
        db.Teams.AddRange(team1, team2);

        // Create Personas
        var personas = new[]
        {
            new AgentPersona { Id = "persona-1", TeamId = "team-1", Name = "Sarah Chen", FirstName = "Sarah", LastName = "Chen", Email = "sarah@company.com", Title = "Senior SDR", Role = "sdr", Tone = "professional", TotalInteractions = 847, SuccessfulInteractions = 312 },
            new AgentPersona { Id = "persona-2", TeamId = "team-1", Name = "Marcus Johnson", FirstName = "Marcus", LastName = "Johnson", Email = "marcus@company.com", Title = "Account Executive", Role = "ae", Tone = "friendly", TotalInteractions = 523, SuccessfulInteractions = 198 },
            new AgentPersona { Id = "persona-3", TeamId = "team-2", Name = "Emily Rodriguez", FirstName = "Emily", LastName = "Rodriguez", Email = "emily@company.com", Title = "Enterprise AE", Role = "ae", Tone = "professional", TotalInteractions = 412, SuccessfulInteractions = 156 },
            new AgentPersona { Id = "persona-4", TeamId = "team-2", Name = "David Kim", FirstName = "David", LastName = "Kim", Email = "david@company.com", Title = "SDR Manager", Role = "manager", Tone = "casual", TotalInteractions = 289, SuccessfulInteractions = 134 },
        };
        db.Personas.AddRange(personas);

        // Create Campaigns
        var campaigns = new[]
        {
            new AgentCampaign { Id = "camp-1", AppId = app.Id, Name = "Q4 Enterprise Push", Description = "Enterprise outreach for Q4", Status = "active", Type = "outreach", TotalLeads = 250, ContactedLeads = 87, ConvertedLeads = 12, RepliedLeads = 34 },
            new AgentCampaign { Id = "camp-2", AppId = app.Id, Name = "Startup Outreach 2024", Description = "Targeting fast-growing startups", Status = "active", Type = "outreach", TotalLeads = 180, ContactedLeads = 45, ConvertedLeads = 8, RepliedLeads = 22 },
            new AgentCampaign { Id = "camp-3", AppId = app.Id, Name = "Tech Leaders Nurture", Description = "Nurture campaign for tech executives", Status = "paused", Type = "nurture", TotalLeads = 120, ContactedLeads = 120, ConvertedLeads = 15, RepliedLeads = 48 },
            new AgentCampaign { Id = "camp-4", AppId = app.Id, Name = "Follow-up Blitz", Description = "Re-engagement campaign", Status = "draft", Type = "follow-up", TotalLeads = 0, ContactedLeads = 0, ConvertedLeads = 0, RepliedLeads = 0 },
        };
        db.Campaigns.AddRange(campaigns);

        // Create Leads
        var leads = new[]
        {
            new AgentLead { Id = "lead-1", CampaignId = "camp-1", PersonaId = "persona-1", FirstName = "John", LastName = "Smith", Email = "john.smith@techcorp.io", Company = "TechCorp Industries", Title = "VP Engineering", Location = "San Francisco, CA", Status = "qualified", Score = 92, Source = "linkedin", EmailsSent = 3, EmailsOpened = 2, Replies = 1, Tags = "[\"enterprise\",\"decision-maker\"]" },
            new AgentLead { Id = "lead-2", CampaignId = "camp-1", PersonaId = "persona-1", FirstName = "Lisa", LastName = "Wong", Email = "lwong@startup.co", Company = "InnovateTech", Title = "CTO", Location = "Austin, TX", Status = "contacted", Score = 87, Source = "cold_email", EmailsSent = 2, EmailsOpened = 1, Replies = 0, Tags = "[\"startup\",\"technical\"]" },
            new AgentLead { Id = "lead-3", CampaignId = "camp-1", PersonaId = "persona-2", FirstName = "Michael", LastName = "Brown", Email = "mbrown@enterprise.com", Company = "Global Solutions Inc", Title = "Director of Operations", Location = "New York, NY", Status = "new", Score = 78, Source = "website", EmailsSent = 0, EmailsOpened = 0, Replies = 0, Tags = "[\"enterprise\",\"operations\"]" },
            new AgentLead { Id = "lead-4", CampaignId = "camp-2", PersonaId = "persona-3", FirstName = "Sarah", LastName = "Davis", Email = "sarah@scale.io", Company = "ScaleUp Ventures", Title = "Founder & CEO", Location = "Seattle, WA", Status = "converted", Score = 95, Source = "referral", EmailsSent = 5, EmailsOpened = 5, Replies = 3, Tags = "[\"founder\",\"investor\"]" },
            new AgentLead { Id = "lead-5", CampaignId = "camp-2", FirstName = "James", LastName = "Wilson", Email = "jwilson@corp.net", Company = "MegaCorp Ltd", Title = "Head of IT", Location = "Chicago, IL", Status = "rejected", Score = 45, Source = "linkedin", EmailsSent = 4, EmailsOpened = 0, Replies = 0, Tags = "[\"enterprise\"]" },
            new AgentLead { Id = "lead-6", CampaignId = "camp-1", FirstName = "Alex", LastName = "Rivera", Email = "alex@fastgrowth.com", Company = "FastGrowth Inc", Title = "Growth Lead", Location = "Miami, FL", Status = "qualified", Score = 88, Source = "webinar", EmailsSent = 2, EmailsOpened = 2, Replies = 1, Tags = "[\"growth\",\"marketing\"]" },
            new AgentLead { Id = "lead-7", CampaignId = "camp-3", FirstName = "Jennifer", LastName = "Wu", Email = "jwu@innovate.tech", Company = "Innovate Technologies", Title = "Product Manager", Location = "Los Angeles, CA", Status = "contacted", Score = 81, Source = "cold_email", EmailsSent = 3, EmailsOpened = 2, Replies = 0, Tags = "[\"product\",\"saas\"]" },
            new AgentLead { Id = "lead-8", CampaignId = "camp-3", FirstName = "Robert", LastName = "Lee", Email = "rlee@bigtech.com", Company = "BigTech Systems", Title = "Engineering Manager", Location = "Denver, CO", Status = "new", Score = 72, Source = "linkedin", EmailsSent = 1, EmailsOpened = 0, Replies = 0, Tags = "[\"technical\",\"manager\"]" },
        };
        db.Leads.AddRange(leads);

        // Create Email Accounts
        var emailAccounts = new[]
        {
            new EmailAccount { Id = "email-1", AppId = app.Id, Email = "outreach@company.com", Name = "Outreach Account", Provider = "gmail", Status = "active", IsVerified = true, DailyLimit = 100, TotalSent = 1247, TotalDelivered = 1198, TotalOpened = 456, TotalClicked = 89, TotalReplied = 67, TotalBounced = 49 },
            new EmailAccount { Id = "email-2", AppId = app.Id, Email = "sales@company.com", Name = "Sales Team", Provider = "outlook", Status = "active", IsVerified = true, DailyLimit = 75, TotalSent = 892, TotalDelivered = 867, TotalOpened = 312, TotalClicked = 56, TotalReplied = 43, TotalBounced = 25 },
            new EmailAccount { Id = "email-3", AppId = app.Id, Email = "new@company.com", Name = "New Account", Provider = "gmail", Status = "warming", IsVerified = true, DailyLimit = 20, WarmupDaysCompleted = 7, TotalSent = 89, TotalDelivered = 85, TotalOpened = 34, TotalClicked = 8, TotalReplied = 5, TotalBounced = 4 },
        };
        db.EmailAccounts.AddRange(emailAccounts);

        // Create LLM Provider - Ollama (configure endpoint in production)
        // NOTE: Update Endpoint to your actual Ollama server URL before using
        var llmProvider = new LlmProvider
        {
            Id = "llm-ollama-1",
            AppId = null, // Global provider for all apps
            ProviderType = "ollama",
            Name = "Ollama Server",
            Endpoint = "http://5.78.98.98:11434", // DevCollective VPS Ollama
            DefaultModel = "dolphin-mistral:latest",
            MaxTokens = 2048,
            Temperature = 0.7,
            TimeoutSeconds = 120,
            Priority = 1,
            IsEnabled = true, // Enable Ollama - make sure ollama serve is running
            UseFallback = true,
            FallbackDelayMs = 1000
        };
        db.LlmProviders.Add(llmProvider);

        await db.SaveChangesAsync();
        Console.WriteLine("Database seeded successfully!");
    }

    /// <summary>
    /// Generates a cryptographically secure password
    /// </summary>
    private static string GenerateSecurePassword(int length = 24)
    {
        const string upperCase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string lowerCase = "abcdefghijklmnopqrstuvwxyz";
        const string digits = "0123456789";
        const string special = "!@#$%^&*()_+-=[]{}|;:,.<>?";
        const string allChars = upperCase + lowerCase + digits + special;

        var password = new char[length];
        var randomBytes = new byte[length];
        RandomNumberGenerator.Fill(randomBytes);

        // Ensure at least one of each required character type
        password[0] = upperCase[randomBytes[0] % upperCase.Length];
        password[1] = lowerCase[randomBytes[1] % lowerCase.Length];
        password[2] = digits[randomBytes[2] % digits.Length];
        password[3] = special[randomBytes[3] % special.Length];

        // Fill the rest randomly
        for (int i = 4; i < length; i++)
        {
            password[i] = allChars[randomBytes[i] % allChars.Length];
        }

        // Shuffle the password
        for (int i = password.Length - 1; i > 0; i--)
        {
            int j = randomBytes[i] % (i + 1);
            (password[i], password[j]) = (password[j], password[i]);
        }

        return new string(password);
    }
}
