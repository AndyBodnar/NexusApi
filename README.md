# NexusApi

> Modern REST API framework for building scalable developer platforms, automation systems, and multi-tenant SaaS applications with .NET 9

[![.NET](https://img.shields.io/badge/.NET-9.0-512BD4?style=flat&logo=dotnet)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![Swagger](https://img.shields.io/badge/Swagger-OpenAPI%203.0-85EA2D?logo=swagger)](https://swagger.io/)

## Overview

NexusApi is a production-ready REST API built with ASP.NET Core 9, featuring JWT authentication, real-time SignalR hubs, LLM integrations, automation workflows, and comprehensive security middleware. Designed for developers building modern web applications, SaaS platforms, and automation tools.

## Features

### Authentication & Security
- **JWT Bearer Authentication** with HTTP-only cookie support
- **Role-based Access Control** (RBAC) for multi-tenant apps
- **API Key Management** for service-to-service auth
- **Account Lockout Protection** against brute force attacks
- **CSRF Protection** middleware
- **Security Headers** (HSTS, CSP, X-Frame-Options)
- **Request Sanitization** and input validation
- **Audit Logging** for compliance

### API Capabilities
- **RESTful API Design** with versioning support
- **Swagger/OpenAPI 3.0** documentation
- **Rate Limiting** per endpoint category
- **Response Caching** for performance
- **FluentValidation** for request validation

### Real-Time Communication
- **SignalR Hubs** for live updates
  - Dashboard Hub - real-time metrics
  - Chat Hub - bot conversations
  - Automation Hub - workflow status

### Automation & Workflows
- **Automation Engine** with trigger-based workflows
- **Background Workers** for scheduled tasks
- **Job Queue** with status tracking
- **Lead Scoring** automation
- **Analytics Processing**

### LLM Integration
- **Multi-Provider LLM Router** (OpenAI, Anthropic, etc.)
- **Bot Personas** with custom system prompts
- **Conversation Management**
- **Token Usage Tracking**

### Email System
- **Email Router** with provider abstraction
- **Template Engine** with variable substitution
- **Email Logging** and delivery tracking
- **Masked Sender Support**

## Tech Stack

| Category | Technology |
|----------|------------|
| Framework | ASP.NET Core 9 |
| Database | SQLite / Entity Framework Core |
| Auth | JWT, BCrypt |
| Real-time | SignalR |
| Validation | FluentValidation |
| Docs | Swagger / OpenAPI |
| Caching | In-Memory Cache |

## Quick Start

### Prerequisites

- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- IDE: Visual Studio 2022, VS Code, or Rider

### Installation

```bash
# Clone the repository
git clone https://github.com/AndyBodnar/NexusApi.git
cd NexusApi

# Copy and configure settings
cp appsettings.Development.example.json appsettings.Development.json
# Edit appsettings.Development.json with your keys

# Restore dependencies
dotnet restore

# Run the application
dotnet run
```

### Configuration

Create `appsettings.Development.json` with required settings:

```json
{
  "Jwt": {
    "Key": "your-secret-key-minimum-32-characters",
    "Issuer": "NexusApi",
    "Audience": "YourApp"
  },
  "Encryption": {
    "Key": "your-32-character-encryption-key"
  }
}
```

## API Documentation

Once running, access Swagger UI at:

```
http://localhost:4000/swagger
```

### API Endpoints

| Module | Endpoint | Description |
|--------|----------|-------------|
| Auth | `POST /api/v1/auth/register` | User registration |
| Auth | `POST /api/v1/auth/login` | User login |
| Auth | `POST /api/v1/auth/refresh` | Refresh tokens |
| Users | `GET /api/v1/users` | List users |
| Agents | `GET /api/v1/agents` | Manage AI agents |
| Automation | `POST /api/v1/automation` | Create workflows |
| Jobs | `GET /api/v1/jobs` | Job queue status |
| Analytics | `GET /api/v1/analytics` | Usage metrics |
| Health | `GET /api/v1/health` | Service health check |

## Project Structure

```
NexusApi/
├── Controllers/          # API endpoints
│   ├── AuthController.cs
│   ├── UsersController.cs
│   ├── AgentsController.cs
│   ├── AutomationController.cs
│   └── ...
├── Services/             # Business logic
│   ├── Llm/              # LLM integrations
│   ├── Email/            # Email services
│   ├── Security/         # Auth & encryption
│   └── Workers/          # Background jobs
├── Models/               # Domain entities
├── DTOs/                 # Data transfer objects
├── Data/                 # EF Core context
├── Middleware/           # Custom middleware
├── Hubs/                 # SignalR hubs
├── Validators/           # FluentValidation rules
└── Program.cs            # App configuration
```

## Security Features

- **Rate Limiting**: Configurable limits per endpoint type
  - Auth endpoints: 5 req/min
  - Password reset: 3 req/5min
  - General API: 100 req/min
  - LLM endpoints: 20 req/min
- **Token Blacklisting**: Invalidate compromised tokens
- **Encrypted Secrets**: AES encryption for sensitive data
- **SQL Injection Prevention**: Parameterized queries via EF Core
- **XSS Protection**: Input sanitization middleware

## Real-Time Features

Connect to SignalR hubs for live updates:

```javascript
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/hubs/dashboard", { accessTokenFactory: () => token })
    .build();

connection.on("MetricsUpdate", (data) => {
    console.log("Live metrics:", data);
});
```

## Contributing

1. Fork the repository
2. Create a feature branch (`git checkout -b feature/amazing-feature`)
3. Commit changes (`git commit -m 'Add amazing feature'`)
4. Push to branch (`git push origin feature/amazing-feature`)
5. Open a Pull Request

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

---

## Keywords

`dotnet` `aspnetcore` `rest-api` `jwt-authentication` `signalr` `swagger` `openapi` `csharp` `web-api` `microservices` `saas` `multi-tenant` `automation` `llm` `ai-integration` `rate-limiting` `security` `entity-framework` `sqlite` `real-time` `websockets` `background-jobs` `email-service` `api-versioning` `fluent-validation`
