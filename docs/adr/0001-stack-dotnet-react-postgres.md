# ADR-0001 — .NET 10, React 19 and PostgreSQL

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

The product is sold as a perpetual licence and installed on the client's server, or hosted by us as a multi-tenant service. A single part-time author builds it. The install must work on a Windows Server or a Linux host that already has a database, without Docker (licensing) and without a language runtime installed.

## Decision

- ASP.NET Core 10 on .NET 10, published as a self-contained binary.
- React 19 with Vite and TypeScript for the interface, served as static files by the same binary.
- PostgreSQL 18 with EF Core and raw SQL for the reporting queries.
- xUnit and Testcontainers for tests; Playwright for end-to-end.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| NestJS 11 + React (the convention of this repository) | Requires a Node runtime or Docker on the client's host. Docker Desktop is a paid licence above 250 employees, and a company's server is exactly where that applies |
| .NET + SQL Server | Familiar to corporate clients, but Express caps at 10 GB and a licence costs money the client did not budget; PostgreSQL installs anywhere and is free |
| Blazor Server | One language and less code, but every interaction needs a live circuit; a recruiter on a flaky VPN would feel it. Also a smaller hiring pool than React |
| Two deployables (API + separate web server) | Doubles the install surface for no benefit: one binary can serve both |

## Consequences

- The repository convention changes for this project; the other sets keep NestJS. Documented here so the divergence is a decision, not drift.
- A Windows Service and a systemd unit are both deliverables; the installer must know both.
- The team's .NET and SQL Server background transfers; EF Core with PostgreSQL is the only new surface.
- The SPA is served from the same origin, so no CORS configuration exists in production.

## Acceptance criteria

A clean Windows Server host with PostgreSQL installed runs the service, serves the SPA over HTTPS and passes the health probes, without Docker and without a .NET runtime installed separately.
