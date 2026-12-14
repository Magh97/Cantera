# Onboarding

How to work on this design, and how to resume it after two weeks away.

**Related:** [`README.md`](README.md) · [`docs/SCAFFOLD.md`](docs/SCAFFOLD.md) · [`docs/TASKS.md`](docs/TASKS.md)

---

## 1. In five minutes

| Step | Command or action |
| :--- | :--- |
| 1 | Read [`README.md`](README.md). It is the thesis in one page |
| 2 | Read [`docs/ACLARACIONES.md`](docs/ACLARACIONES.md). It is why every other document looks the way it does |
| 3 | Read [`docs/REQUIREMENTS.md`](docs/REQUIREMENTS.md) section by section until the 17 module names mean something |
| 4 | Open [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) and follow the module graph |
| 5 | Run the four checks and confirm they pass before changing anything |

## 2. Reading order by intent

| If you want to… | Read |
| :--- | :--- |
| Understand the product | `README.md` → `REQUIREMENTS.md` → `ROADMAP.md` |
| Understand a rule | `SPEC.md` (rules `RN-01` to `RN-60`) |
| Understand a failure | `FLOWS.md`, the failure table under each sequence |
| Change a screen | `UI.md` → `DESIGN-SYSTEM.md` (tokens and prohibitions) |
| Change the data model | `SCHEMA.md` → `TRACEABILITY.md` → the ADRs it cites |
| Start coding | `SCAFFOLD.md` → `TASKS.md` → `DEPENDENCIAS.md` |
| Operate an install | `OPERATIONS.md` → `SECURITY.md` declared gaps |

## 3. Repository commands

```bash
# Documentation gates
python .agents/skills/docs-pipeline/scripts/run-all.py .

# Individual gates, when one fails and the output is not enough
python .agents/skills/docs-pipeline/scripts/check-docs.py .
python .agents/skills/docs-pipeline/scripts/check-traceability.py .
python .agents/skills/docs-pipeline/scripts/check-consistency.py .
python .agents/skills/docs-pipeline/scripts/check-tasks.py .

# Build, test and package (T-001)
dotnet build -warnaserror
dotnet test tests/Cantera.UnitTests/Cantera.UnitTests.csproj
dotnet test tests/Cantera.ContractTests/Cantera.ContractTests.csproj
powershell -ExecutionPolicy Bypass -File scripts/test-integration.ps1   # integration, in chunks
npm --prefix web ci
npm --prefix web run lint
npm --prefix web run build
powershell -ExecutionPolicy Bypass -File scripts/publish.ps1

# On Linux/CI the integration runner has the same twin; build once and skip the rebuild
bash scripts/test-integration.sh --no-build

# Anti-slop: the prohibitions in DESIGN-SYSTEM.md section 11, machine-checked
python scripts/check-slop.py .

# End to end: builds the client, starts the API, runs Playwright with axe
npm --prefix web exec playwright install chromium   # once per machine
powershell -ExecutionPolicy Bypass -File scripts/e2e.ps1

# Backup and the timed restore rehearsal (SYS-02, SYS-03)
powershell -ExecutionPolicy Bypass -File scripts/backup.ps1
powershell -ExecutionPolicy Bypass -File scripts/restore.ps1

# The whole stack in containers: development and hosted mode only, never a client host
powershell -ExecutionPolicy Bypass -File scripts/docker-up.ps1
docker compose logs --follow app
docker compose down

# Local exploration without a second factor: the administrator signs in with the password only
# (IAM-09 is on by default; the e2e and perf harnesses switch it off the same way)
powershell -ExecutionPolicy Bypass -File scripts/docker-up.ps1 -SkipMfa

# Development dataset for the tenant: org chart, 20 job templates, 20 document types,
# 7 channels, 35 publications, 5 questionnaires, 3 contract templates, 55 employees and the
# approver chain. It clears the tenant's rows first.
powershell -ExecutionPolicy Bypass -File scripts/dev/seed.ps1

# Hiring flows on top of the seed: requests in every approval state and ninety applications from
# received to contracted, with screenings, interviews and scorecards, finalists, offers and one
# registered contract whose hash verifies against the PDF in the storage volume. It also seeds a
# client with submissions and placements, a published health questionnaire with procedures, and
# links candidate 9's portal access and personal record through the API.
powershell -ExecutionPolicy Bypass -File scripts/dev/flows.ps1

# Local infrastructure: Docker runs on the developer machine only (ADR-0001)
powershell -ExecutionPolicy Bypass -File scripts/dev-db.ps1     # PostgreSQL 18 on 5432
powershell -ExecutionPolicy Bypass -File scripts/dev-cert.ps1   # cantera.local and localhost, trusted for the current user

# Database
dotnet tool restore
dotnet ef database update -p src/Cantera.Infrastructure -s src/Cantera.Api

# Provision the installation tenant and its first administrator (TEN-07 owns the real command)
$env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera"
dotnet run --project src/Cantera.Worker -- --provision --slug acme --email admin@acme.test --password "Cantera.2026!"

# Run the API over TLS on https://cantera.local:7080; the client proxies /api to it
dotnet run --project src/Cantera.Api
npm --prefix web run dev
```

Sign in against the running API:

```powershell
curl.exe --resolve cantera.local:7080:127.0.0.1 -H "Content-Type: application/json" `
  -d '{\"email\":\"admin@acme.test\",\"password\":\"Cantera.2026!\"}' `
  https://cantera.local:7080/api/v1/auth/login
```

`scripts/dev-db.ps1` needs Docker; the client's host does not (ADR-0001). Without the certificate the API falls back to `http://localhost:5080` in Development and refuses to start in Production. Production takes the certificate password and the connection string from the host: `Tls__CertificatePassword` and `ConnectionStrings__Default`, or an `appsettings.Production.json` next to the binary.

The development certificate answers to **`https://localhost`**, to `https://cantera.local` and to the machine's LAN address, because the script puts all three in its subject alternative names. Opening the app locally needs no hosts entry and no administrator. Chrome and Edge read the Windows store and trust it; Firefox keeps its own and needs `security.enterprise_roots.enabled=true` in `about:config` or an import of `certs/cantera.local.cer`.

From another device on the same network, `https://<lan-address>` works if two things are true: the certificate's public part is installed on that device, and an inbound rule for 443 exists. The second one is an administrator's decision:

```powershell
New-NetFirewallRule -DisplayName "Cantera HTTPS (dev)" -Direction Inbound -Protocol TCP -LocalPort 443 -Action Allow -Profile Domain,Private
```

The address changes when DHCP hands out a different one; rerun `scripts/dev-cert.ps1` and the certificate follows it.

The gates themselves are described in [`.agents/skills/docs-pipeline/SKILL.md`](.agents/skills/docs-pipeline/SKILL.md).

## 4. The rules of this repository

| Rule | Consequence of breaking it |
| :--- | :--- |
| A requirement gets an ID before it is written anywhere else | Nothing can reference it and traceability becomes retroactive guesswork |
| An accepted ADR is superseded, never edited | The reasoning history is destroyed |
| Money is `numeric(19,4)`, time is `timestamptz` in UTC | Rounding and DST bugs that surface months later |
| A tenant filter is in the query **and** in the policy | One missing filter is a cross-tenant leak |
| A task is at most 8 hours including tests and QA | A day becomes three and the plan stops being a plan |
| A document that changes moves to `docs/archive/` | The question "why did this change?" loses its answer |

## 5. Language split

| Surface | Language |
| :--- | :--- |
| README, ARCHITECTURE, API, SCHEMA, ADRs, agent-docs, DESIGN-SYSTEM, UI, SECURITY, FLOWS, SPEC, TRACEABILITY, GLOSSARY, NFR | English |
| ACLARACIONES, TASKS, RIESGOS, DEPENDENCIAS, SCAFFOLD | Spanish |
| UI copy and domain terms | Spanish (Mexico) |
| Code identifiers and database names | English |

The split is by reader, not by taste. A working document is read by the author; a design document is read by a reviewer or a model.

## 6. Resuming after a break

| Question | Where the answer lives |
| :--- | :--- |
| What was decided and why? | `docs/ACLARACIONES.md`, the register and the open items with dates |
| What is next? | `docs/TASKS.md`, the first task whose dependency is done |
| What is blocked? | `docs/RIESGOS.md`, the five that matter |
| What is not built on purpose? | `REQUIREMENTS.md` declared exclusions and `SECURITY.md` declared gaps |
| What did I believe that turned out false? | `ACLARACIONES.md` section 1.3, the arithmetic that did not fit |

## 7. Conventions for a new document

1. Add the file under `docs/` and link it from `README.md` and from `docs/` neighbours that need it.
2. If it introduces a requirement, it gets an ID and a row in `TRACEABILITY.md`.
3. If it introduces a decision, it gets an ADR with the rejected alternatives.
4. Run the four gates before committing.
5. Commit as `docs(<project>): <what changed>`, with the reason in the body, not the diff.
