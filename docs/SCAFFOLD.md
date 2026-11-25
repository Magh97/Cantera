# Scaffold

Repository layout and the order to execute the first wave. The tree is the plan of the code, not the code.

**Related:** [`TASKS.md`](TASKS.md) · [`ARCHITECTURE.md`](ARCHITECTURE.md) · [`DEPENDENCIAS.md`](DEPENDENCIAS.md) · [`OPERATIONS.md`](OPERATIONS.md)

---

## 1. Repository tree

```
cantera/
├── src/
│   ├── Cantera.Api/                 endpoints, middleware, OpenAPI wiring
│   │   ├── Endpoints/               one file per module
│   │   ├── Middleware/              tenancy, errors, correlation
│   │   └── Program.cs
│   ├── Cantera.Domain/              entities, state machines, invariants; no dependencies
│   │   ├── Tenant/ Iam/ Audit/ Org/ Catalogs/
│   │   ├── Requests/ Vacancies/ Intake/ Candidates/
│   │   ├── Questionnaires/ Pipeline/ Interviews/
│   │   └── Offers/ Contracts/ Notifications/ Reports/
│   ├── Cantera.Application/         use cases, validators, ports
│   │   ├── Abstractions/            IStorage, INotifier, IClock, ICurrentTenant
│   │   └── <module>/                handler, request, validator, response
│   ├── Cantera.Infrastructure/      EF Core, adapters
│   │   ├── Persistence/             DbContext, configurations, migrations
│   │   ├── Storage/                 LocalStorage, S3Storage
│   │   ├── Mail/                    SmtpNotifier, ImapPoller
│   │   └── Licensing/               LicenceFileVerifier
│   └── Cantera.Worker/              the same binary, --worker
├── web/
│   ├── src/
│   │   ├── routes/                  home/ requests/ vacancies/ candidates/ catalogs/ admin/
│   │   ├── components/              the twelve base components
│   │   ├── styles/                  tokens.css, base.css, print.css
│   │   ├── icons/sprite.svg
│   │   └── api/                     typed client generated from openapi.yaml
│   ├── e2e/                         Playwright + axe, run by scripts/e2e.ps1
│   └── vite.config.ts
├── tests/
│   ├── Cantera.UnitTests/
│   ├── Cantera.IntegrationTests/    Testcontainers PostgreSQL
│   └── Cantera.ContractTests/       generated from the OpenAPI document
├── docs/                            this set
├── scripts/
│   ├── publish.ps1                  self-contained win-x64 and linux-x64
│   ├── dev-db.ps1                   PostgreSQL 18 in Docker, developer machine only
│   ├── dev-cert.ps1                 the cantera.local certificate, trusted per user
│   ├── docker-up.ps1                builds the image and raises the stack
│   ├── install.ps1 / install.sh
│   └── backup.ps1 / backup.sh
├── certs/                           TLS material, git-ignored
├── .github/workflows/
│   ├── docs.yml                     the four documentation gates
│   └── build.yml                    restore, build, test, publish
├── .gitattributes                   eol=lf
├── .gitignore
├── Dockerfile                       development and hosted mode only (ADR-0001)
├── docker-compose.yml               client plus the database, one command
├── Cantera.sln
└── README.md
```

## 2. Module folder shape

Each module repeats one shape, so a new developer can navigate any of them:

```
<Module>/
├── Domain/            entity, state machine, invariants, domain events
├── Application/       handler, command/query, validator, port
├── Infrastructure/    EF configuration, repository-free queries
└── Endpoints/         route definition, request and response
```

No repository interface over EF. A handler uses `DbContext` directly; the module boundary is the guard, not an abstraction layer.

## 3. Execution order for the first wave

| Order | Task | Why here |
| :--- | :--- | :--- |
| 1 | T-001 | The build and the test harness before any feature |
| 2 | T-002 | The host proves TLS and the service before domain code |
| 3 | T-003 | The initial migration fixes the tenancy shape |
| 4 | T-004 | Isolation is proved before anything is stored |
| 5 | T-005, T-006, T-007 | Authentication, session and the role inventory |
| 6 | T-008 | Health, so every later step can be verified |
| 7 | T-009 | The shell and login screen, so the API has a real client |
| 8 | T-010 | Backup and restore before real data exists |
| 9 | T-011 → T-016 | Organization, roster, users and audit |
| 10 | T-017 → T-022 | Catalogs and settings |
| 11 | T-023 → T-026 | Catalog screens |

The rest of the wave follows [`TASKS.md`](TASKS.md); the dependency column is the actual order.

## 4. Definition of done per commit

| Check | Command |
| :--- | :--- |
| Build | `dotnet build -warnaserror` |
| Unit and integration | `dotnet test` |
| Web | `npm run lint && npm run build` |
| Contract | contract tests against `docs/api/openapi.yaml` |
| Docs | `python .agents/skills/docs-pipeline/scripts/run-all.py .` |

A commit that touches an endpoint without touching the contract fails the contract test, which is the only way the contract stays the source of truth.

## 5. What not to create

| Not created | Why |
| :--- | :--- |
| A repository or unit-of-work abstraction | EF Core is already both; the extra layer only hides the query |
| A generic `Result<T>` used everywhere | Business errors are typed; a generic wrapper makes every signature unreadable |
| A shared `Utils` folder | It becomes the drawer where boundaries go to die |
| A mapper library | Mapping is four lines per endpoint and the compiler checks it |
| A UI component library with its own theme | The design system is the theme; two systems is one too many |
