# STACK

Versions, commands, configuration, boundaries.

## Runtime
| Item | Version |
|------|---------|
| .NET | 10 LTS |
| ASP.NET Core | 10 |
| EF Core + Npgsql | 10 |
| PostgreSQL | 18 |
| Node | 22 LTS (build only) |
| React | 19 |
| Vite | 7 |
| TypeScript | 5.x strict |

## Key packages
Server: Konscious Argon2, MailKit, FluentValidation, Serilog.
Client: React Router 7, TanStack Query 5, Radix Primitives, Zod 4.
Tests: xUnit, Testcontainers, WireMock.Net, Playwright, axe-core, k6.

## Commands (after T-001)
```
dotnet build -warnaserror
dotnet test
dotnet run --project src/Cantera.Api
dotnet run --project src/Cantera.Api -- --worker
npm --prefix web run dev
npm --prefix web run build
npm --prefix web run lint
python .agents/skills/docs-pipeline/scripts/run-all.py .
```

## Configuration
| Key | Purpose |
|-----|---------|
| `ConnectionStrings:Default` | PostgreSQL, includes the login |
| `Storage:Root` | Files outside the web root |
| `Storage:Kind` | `local` or `s3` |
| `Public:BaseUrl` | Absolute URLs in emails |
| `Licence:Path` | Signed licence file |
| `Tenant:Slug` | The single tenant in an on-premise install |

Secrets (SMTP, IMAP, licence key) live in `tenant_setting`, encrypted. Never in `appsettings`.

## Boundaries
| Not used | Why |
|----------|-----|
| Docker on the client host | Licence and complexity (ADR-0001) |
| Redis, RabbitMQ | The outbox table is the queue |
| MediatR, AutoMapper | Indirection with no reader |
| A UI kit with its own theme | The design system is the theme |
| Provider-specific cloud APIs | Portability is a product requirement |
