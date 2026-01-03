using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Asp.Versioning;
using DevApi.Data;
using DevApi.Services;
using DevApi.Services.Llm;
using DevApi.Services.Email;
using DevApi.Services.Workers;
using DevApi.Services.Security;
using DevApi.Middleware;
using DevApi.Hubs;
using FluentValidation;
using FluentValidation.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Configure request size limits
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10 MB max body size
    options.Limits.MaxRequestHeadersTotalSize = 32 * 1024; // 32 KB max headers
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(30);
});

// Add services
builder.Services.AddControllers();
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddEndpointsApiExplorer();

// API Versioning
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true;
    options.ApiVersionReader = ApiVersionReader.Combine(
        new UrlSegmentApiVersionReader(),
        new HeaderApiVersionReader("X-Api-Version"));
}).AddApiExplorer(options =>
{
    options.GroupNameFormat = "'v'VVV";
    options.SubstituteApiVersionInUrl = true;
});

// Swagger with Security Definitions
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "DevApi",
        Version = "v1",
        Description = "Developer API for managing apps, users, and automation",
        Contact = new OpenApiContact
        {
            Name = "DevApi Support",
            Email = "support@devapi.com"
        }
    });

    // JWT Bearer Authentication
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT Authorization header using the Bearer scheme. Enter your token without the 'Bearer ' prefix."
    });

    // Cookie Authentication (primary method)
    options.AddSecurityDefinition("Cookie", new OpenApiSecurityScheme
    {
        Name = "access_token",
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Cookie,
        Description = "HTTP-only cookie containing JWT access token (set automatically on login)"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// SignalR for real-time updates
builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
});

// Database - use connection string from configuration with resiliency settings
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=devapi.db;Mode=ReadWriteCreate;Cache=Shared;Pooling=true";
builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseSqlite(connectionString, sqliteOptions =>
    {
        sqliteOptions.CommandTimeout(30); // 30 second timeout for commands
    });

    // Enable detailed errors and logging in development
    if (builder.Environment.IsDevelopment())
    {
        options.EnableDetailedErrors();
        options.EnableSensitiveDataLogging();
    }
});

// JWT Authentication - REQUIRE key from configuration (no fallback)
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
{
    throw new InvalidOperationException(
        "JWT Key must be configured in appsettings.json and be at least 32 characters. " +
        "Set Jwt:Key in your configuration or environment variables.");
}
var key = Encoding.ASCII.GetBytes(jwtKey);
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "DevApi";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "DevDashboard";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    // Require HTTPS in production
    options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(key),
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(1)
    };

    // Token can come from: Authorization header, cookies, or query string (SignalR)
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var path = context.HttpContext.Request.Path;

            // 1. For SignalR hubs, check query string first
            if (path.StartsWithSegments("/hubs/dashboard") ||
                path.StartsWithSegments("/hubs/chat") ||
                path.StartsWithSegments("/hubs/automation"))
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken))
                {
                    context.Token = accessToken;
                    return Task.CompletedTask;
                }
            }

            // 2. Check httpOnly cookie (primary auth method)
            var cookieToken = context.Request.Cookies["access_token"];
            if (!string.IsNullOrEmpty(cookieToken))
            {
                context.Token = cookieToken;
            }

            return Task.CompletedTask;
        }
    };
});

// CORS - Allow dashboard origins from configuration
var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:3000", "http://localhost:3001" };
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowDashboard", policy =>
    {
        policy.WithOrigins(corsOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// Rate Limiting - Protect auth endpoints from brute force attacks
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Auth endpoints: 5 requests per minute per IP (strict for login/register)
    options.AddFixedWindowLimiter("auth", limiter =>
    {
        limiter.PermitLimit = 5;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiter.QueueLimit = 0; // No queuing - reject immediately
    });

    // Password reset: 3 requests per 5 minutes per IP (very strict)
    options.AddFixedWindowLimiter("password-reset", limiter =>
    {
        limiter.PermitLimit = 3;
        limiter.Window = TimeSpan.FromMinutes(5);
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiter.QueueLimit = 0;
    });

    // General API: 100 requests per minute per IP
    options.AddFixedWindowLimiter("api", limiter =>
    {
        limiter.PermitLimit = 100;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiter.QueueLimit = 2;
    });

    // LLM endpoints: 20 requests per minute per IP (expensive operations)
    options.AddFixedWindowLimiter("llm", limiter =>
    {
        limiter.PermitLimit = 20;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiter.QueueLimit = 2;
    });

    // Email endpoints: 30 requests per minute per IP
    options.AddFixedWindowLimiter("email", limiter =>
    {
        limiter.PermitLimit = 30;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiter.QueueLimit = 0;
    });

    // Global fallback policy
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 200,
                Window = TimeSpan.FromMinutes(1)
            }));
});

// Security Services
builder.Services.AddSingleton<IEncryptionService, EncryptionService>();
builder.Services.AddSingleton<IAccountLockoutService, AccountLockoutService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();

// Memory cache for lockout service
builder.Services.AddMemoryCache();

// Custom Services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ITokenService, TokenService>();

// LLM Services
builder.Services.AddHttpClient();
builder.Services.AddScoped<LlmRouterService>();

// Automation Services
builder.Services.AddScoped<AutomationService>();

// Bot Chat Services
builder.Services.AddScoped<BotChatService>();

// Real-time Notification Service
builder.Services.AddSingleton<NotificationService>();

// Email Services with masking support
builder.Services.AddScoped<EmailRouterService>();
builder.Services.AddScoped<IEmailTemplateService, EmailTemplateService>();

// Job Queue Services
builder.Services.AddScoped<IJobService, JobService>();

// Background Workers (Autopilot)
builder.Services.AddHostedService<AutomationWorker>();
builder.Services.AddHostedService<LeadScoringWorker>();
builder.Services.AddHostedService<AnalyticsWorker>();
builder.Services.AddHostedService<TokenCleanupWorker>();

// Response Caching
builder.Services.AddResponseCaching();

var app = builder.Build();

// Configure pipeline - Exception handling first
app.UseExceptionMiddleware();

// Security headers (before any response is sent)
app.UseSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    // HTTPS redirection and HSTS in production
    app.UseHttpsRedirection();
    app.UseHsts();
}

app.UseCors("AllowDashboard");
app.UseRequestLogging();
app.UseResponseCaching();
app.UseContentTypeValidation();
app.UseRequestSanitization();
app.UseCsrfProtection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseTokenBlacklist();
app.UseAuthorization();

// SignalR Hub endpoints
app.MapHub<DashboardHub>("/hubs/dashboard");
app.MapHub<BotChatHub>("/hubs/chat");
app.MapHub<AutomationHub>("/hubs/automation");

app.MapControllers();

// Seed database
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    await SeedData.Initialize(db);
}

var logger = app.Services.GetRequiredService<ILogger<Program>>();
logger.LogInformation("API running on http://localhost:4000");
app.Run("http://localhost:4000");
