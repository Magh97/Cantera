# Performance and load

NFR-1 and NFR-2 describe targets — p95 per read, per write, per report and per screen — that
mean nothing without a dataset and a run. This document is the harness that produces both: a
dedicated tenant with a large, reproducible dataset, four k6 profiles, a Playwright render
measurement and a Lighthouse pass. It is deliberately separate from the demo: the demo is
curated and small, this tenant is large and disposable.

The harness is not a certification. The numbers below were taken on a development laptop with
PostgreSQL in Docker and the API in the same host. The NFRs describe a 4 vCPU / 8 GB
installation; use this as a relative baseline and re-run on the target hardware for a number
that can be defended to a client.

## The dataset

Everything lives in the `perf` tenant (`perf.localhost`), built by
[`scripts/perf/seed.sql`](../scripts/perf/seed.sql). The seed deletes only that tenant's rows
and rebuilds them with set-based SQL (`generate_series`, temporary tables), then runs `ANALYZE`.
It is safe to run repeatedly; never point it at a tenant with real data.

| Entity | Rows | Feeds |
| :--- | ---: | :--- |
| `candidate` | 50,000 | NFR-1.4, NFR-2.2 |
| `application` | 50,000 | NFR-1.1, NFR-1.4, NFR-2.1 |
| `stage_transition` | 134,300 | funnel, SLA, time metrics |
| `org_unit` | 10 | org chart |
| `position` | 500 | NFR-1.7 |
| `employee` | 450 (400 active, 50 terminated) | NFR-1.7 |
| `job_template` | 10, each with required documents | document checklist |
| `headcount_request` | 200 (63 awaiting approval) | NFR-1.1 |
| `vacancy` | 10 | pipeline, time to fill |
| pipeline vacancy | 1,000 applications | NFR-1.3 (stricter than 300) |
| write vacancy | 10,000 applications in Received | NFR-1.2 |
| `interview` | 1,000 with two panel members | agenda, sources |
| `offer` / `contract` | 500 | NFR-1.4 time to fill, cost per hire |
| `stored_file` | 500 distinct contracts | reports |
| client / profile / submission / placement | 20 / 20 / 200 / 200 | client report, placements |
| `user_account` | 50 (`perf1@perf.test` … `perf50@perf.test`) | NFR-2.5 |

Dates are relative to the run. Candidates are created inside the last 24 months so the report
cohort is all 50,000 at the widest range NFR-1.4 measures; the contract trail covers the same
window.

## Isolation and the role that measures

The API that measures must run as `cantera_app`, the `NOSUPERUSER NOBYPASSRLS` role created by
[`scripts/perf/role.sql`](../scripts/perf/role.sql). If the runtime is the owner, every query
bypasses row-level security and the numbers leave out the policy. The seed and provisioning
keep using the owner.

The tenant, the host and the admin are provisioned once:

```powershell
.\scripts\perf\refresh.ps1 -Provision
```

After that, every refresh is:

```powershell
.\scripts\perf\refresh.ps1
```

It writes the fixtures the profiles read (all ignored by git):

- `perf/data/ids.json`: tenant, stages, channels, request/vacancy ids, 5,000 candidate ids.
- `perf/data/write-apps.txt`: 10,000 applications in Received, one per line.
- `perf/data/sample.pdf`: a 20 KB upload for manual checks.

## Running the API under measurement

Use a build without the development request log; the JSON console at `Information` adds
2–3× to every request and dominates the result. `--Logging:*=Warning` overrides both
`appsettings.json` and `appsettings.Development.json`.

```powershell
$env:ConnectionStrings__Default='Host=localhost;Port=5432;Database=cantera;Username=cantera_app;Password=cantera'
$env:Database__MigrateOnStart='false'
$env:AllowedHosts='localhost;perf.localhost'
$env:Auth__RateLimit__PermitLimit='2000'      # 50 sign-ins do not fit the production 120/min
dotnet run --project src/Cantera.Api --no-build -- `
  --Logging:LogLevel:Default=Warning `
  --Logging:LogLevel:Microsoft.AspNetCore=Warning `
  --Logging:LogLevel:Cantera=Warning
```

The API listens on `https://localhost:7080` and resolves the tenant from `Host: perf.localhost`.
k6 sends that header and `insecureSkipTLSVerify: true`; the certificate is the development one.

## Windows + WSL: 4 vCPU / 8 GB under test

A 12 core / 24 GB Windows host is a good fit: give the WSL distro the target shape and keep
the load generator on Windows, outside that budget. Do not run k6 inside the 4 vCPU.

1. Copy [`scripts/perf/wslconfig.example`](../scripts/perf/wslconfig.example) to
   `%UserProfile%\.wslconfig`, run `wsl --shutdown`, reopen the distro and verify:

   ```bash
   nproc        # 4
   free -h      # about 7.8 GiB
   ```

2. Install **Docker Engine inside the distro**, not Docker Desktop: Desktop runs its engine in
   its own WSL VM and `.wslconfig` does not cap it, so the SUT would not really be 4/8. Clone
   the repository inside the Linux filesystem (not `/mnt/c`) and start PostgreSQL:

   ```bash
   git clone https://github.com/Magh97/Cantera.git ~/cantera
   cd ~/cantera
   bash scripts/perf/db.sh     # same container, credentials and port as dev-db.ps1
   ```

3. Build the artifact the installer ships and seed the tenant:

   ```bash
   dotnet tool restore
   ConnectionStrings__Default='Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera' \
     dotnet ef database update --project src/Cantera.Infrastructure --startup-project src/Cantera.Api
   dotnet build Cantera.sln -c Release
   bash scripts/perf/publish.sh          # SPA + API, Release, linux-x64, wwwroot
   bash scripts/perf/refresh.sh --provision
   ```

   The first run needs the schema before `refresh.sh --provision`: provisioning writes the tenant
   and its catalogues, and on an empty database it has no tables to write into.

4. Run the API as `cantera_app`, with TLS on 7080 and the request log off:

   ```bash
   bash scripts/perf/api.sh
   ```

   It creates the development certificate if it is missing, sets `Tls__CertificatePath`,
   `AllowedHosts=localhost;perf.localhost` and `Auth__RateLimit__PermitLimit=2000`.

5. From Windows, verify the WSL port forwarding:

   ```powershell
   curl.exe -k -H "Host: perf.localhost" https://localhost:7080/api/v1/health/live
   ```

6. Install k6 on Windows (`winget install k6` or the official zip). Keep a Windows clone of the
   repository for the profiles and copy the fixtures after every refresh, because the seed
   regenerates candidate and application ids:

   ```bash
   # inside WSL, to a Windows clone at C:\Projects\cantera
   cp -R ~/cantera/perf/data /mnt/c/Projects/cantera/perf/
   ```

   ```powershell
   .\scripts\perf\k6.ps1 reads.js
   .\scripts\perf\k6.ps1 writes.js -Env @{ DURATION = '2m' }
   ```

   `k6.ps1` uses the native binary when it is on `PATH` and falls back to the image. The
   Docker fallback rewrites `localhost` to `host.docker.internal`, which does not always reach
   a WSL-forwarded port; native k6 is the reliable path for this setup.

7. The published API already serves the SPA. Add `127.0.0.1 perf.localhost` to the Windows
   `hosts` file and measure the browser from Windows:

   ```powershell
   $env:PERF_URL='https://perf.localhost:7080'
   node perf/chart.mjs
   npx --yes lighthouse https://perf.localhost:7080/ `
     --only-categories=performance `
     --chrome-flags="--headless=new --ignore-certificate-errors" `
     --output=json --output-path=perf/results/lighthouse.json
   ```

   `perf/chart.mjs` sets `ignoreHTTPSErrors` because the development certificate is issued for
   `localhost`, not `perf.localhost`. The host header still resolves the perf tenant. If WSL
   localhost forwarding is disabled, point `perf.localhost` in the Windows `hosts` file at the
   distro address (`wsl hostname -I`) instead of `127.0.0.1`.

If you use Docker Desktop despite the caveat, cap its Resources to 4 CPUs / 8 GB as well; but
the honest setup is Docker Engine inside the limited distro.

## The profiles

| Profile | Scenario | Threshold | NFR |
| :--- | :--- | :--- | :--- |
| `perf/k6/reads.js` | 50 VUs, 5 min, 12 reads round-robin | p95 ≤ 300 ms per endpoint and overall, failed < 1% | NFR-1.1, NFR-2.5 |
| `perf/k6/writes.js` | 20 VUs, 5 min, create + move + upload | p95 ≤ 500 ms per endpoint and overall, failed < 1% | NFR-1.2 |
| `perf/k6/pipeline.js` | 10 VUs, 2 min, one 1,000-card pipeline | p95 ≤ 800 ms | NFR-1.3 |
| `perf/k6/reports.js` | 20 iterations of the nine reports | p95 ≤ 2 s per report | NFR-1.4 |

Each VU signs in with its own seeded account in `setup()`, so the roles lookup, the tenant
binding and RLS run on every request. The profiles tag each request with `endpoint`, and the
thresholds name the endpoint that failed, not just the average.

## The scheduled gate

[`.github/workflows/perf.yml`](../.github/workflows/perf.yml) runs
[`scripts/perf/gate.sh`](../scripts/perf/gate.sh) every Monday and on demand. The script starts
PostgreSQL, migrates as the owner, seeds the perf tenant, publishes the API, starts it as
`cantera_app`, and runs `reports.js` and `pipeline.js`: a p95 outside the threshold fails the job.
It is the two profiles whose numbers do not depend on the host, not a replacement for the
measured pass below. The evidence (`perf/results/reports.json`, `pipeline.json`, `api.log`) is
uploaded when the job fails.

The read and write profiles stay out of CI until the dedicated 4 vCPU / 8 GB host exists: their
thresholds measure that machine, and a shared runner would turn host variance into a red build.

`scripts/perf/k6.ps1` runs the profile with the native k6 binary when it is on `PATH`; the
official image is the fallback (it copies `perf/` into the container because Docker Desktop
mounted the repository subfolder as empty in this environment):

```powershell
.\scripts\perf\k6.ps1 writes.js
.\scripts\perf\k6.ps1 reads.js -Env @{ DURATION = '1m' } -Summary
```

`-Summary` writes `perf/results/<profile>.json`. With a local k6 binary the same profiles run
directly from the repository root:

```bash
k6 run perf/k6/reads.js --summary-export=perf/results/reads.json
```

The profiles are ordered: run `refresh.ps1` (Windows) or `refresh.sh` (WSL/Linux) before
`writes.js` so the 10,000 cards start in Received and every move is a valid transition. A
second run without a refresh answers 409 on the cards the first run already moved; that is the
state machine working, not a load failure.

## The client

NFR-1.6 and NFR-1.7 are measured on the browser, not with k6.

```powershell
# The chart: 500 positions, 400 holders, 20 renders per mode (tabla, árbol, grafo).
node perf/chart.mjs

# First contentful paint of the sign-in screen: mobile profile, median of 5.
npx --yes lighthouse http://perf.localhost:5173/ `
  --only-categories=performance --chrome-flags="--headless=new" `
  --output=json --output-path=perf/results/lighthouse.json
```

`perf/chart.mjs` signs in through the sheet and reaches the chart by an in-app link, so the
access token stays in memory exactly as in a real session; it then switches modes and records
the time until each mode's DOM is visible. It exits non-zero when a p95 leaves the target.
The Vite dev server (or `vite preview`) must allow `perf.localhost`; `web/vite.config.ts` does.

## Results on the development machine

Taken 2026-12-09. API `Release`, PostgreSQL 18 in Docker on the same host, request logging at
`Warning`, one API process. The machine is below the 4 vCPU / 8 GB target, so treat these as a
floor, not a certificate.

| Measurement | Result | Target | Status |
| :--- | ---: | ---: | :--- |
| Reads, 50 VUs, 30 s, 12 reads | p95 184 ms overall; worst endpoint 286 ms; 5,604 checks, 0 failed | 300 ms | pass |
| Writes, 20 VUs, 30 s, 1,563 operations | p95 321 ms, 0 failed | 500 ms | pass |
| Pipeline, 10 VUs, 1,000 cards | p95 89 ms | 800 ms | pass |
| Reports, 20 iterations: time metrics | p95 1.16 s | 2 s | pass |
| Reports: SLA | p95 0.82 s | 2 s | pass |
| Reports: funnel / sources | p95 0.39 s / 0.32 s | 2 s | pass |
| Reports: the other five | p95 16–180 ms | 2 s | pass |
| Org chart, 20 renders: table / tree / graph | p95 116 / 100 / 39 ms | 800 ms | pass |
| Sign-in FCP, Lighthouse mobile | 0.60 s | 1.5 s | pass |

The first read pass was red: `GET /requests` reached 10.8 s p95 at 50 VUs and dragged the light
endpoints down with it. The cause was the list resolving approvals and the approval chain one
request at a time: 63 pending requests became ~190 round trips per call. The list now reads the
approval trail in two queries and the chain in four, once for the whole page; the endpoint is at
241 ms p95 and the 12 reads together at 184 ms, 159 requests/second, no failures. The read
profile measures the twelve ordinary reads; the pipeline (NFR-1.3) and the org chart (NFR-1.7)
keep their own profiles and looser targets because they carry a whole board or tree.

## Results on the 4 vCPU / 8 GB WSL host

Taken 2026-12-14. Ubuntu 26.04 in WSL2 on a 24-thread / 64 GB Windows host, capped by
`.wslconfig` at 4 vCPU / 8 GB (7.8 GiB inside), Docker Engine 29.1.3 and PostgreSQL 18 inside the
distro, API `Release` self-contained `linux-x64` as `cantera_app` on `0.0.0.0:7080`, request log
at `Warning`. k6 v2.4.0 ran natively on Windows, outside the budget; the client pass used the
Vite dev server and Chrome on Windows. The perf tenant was seeded after fixing the 24-month
request date described below.

| Measurement | Result | Target | Status |
| :--- | ---: | ---: | :--- |
| Reads, 50 VUs, 5 min, 12 reads | p95 107.4 ms overall; worst endpoint `candidates.search` 161.2 ms; 60,819 requests, 0 failed | 300 ms | pass |
| Writes, 20 VUs, 5 min | p95 71.8 ms overall; worst `candidate.upload` 77.3 ms; 17,927 iterations, 0 failed | 500 ms | pass |
| Pipeline, 10 VUs, 2 min, 1,000 cards | p95 36.8 ms; 2,290 iterations, 0 failed | 800 ms | pass |
| Reports, 20 iterations: time metrics | p95 1.11 s | 2 s | pass |
| Reports: SLA / funnel | p95 0.67 s / 0.37 s | 2 s | pass |
| Reports: sources / cost per hire | p95 0.24 s / 0.06 s | 2 s | pass |
| Reports: the other four | p95 19–48 ms | 2 s | pass |
| Org chart, 20 renders: table / tree / graph | p95 138 / 90 / 38 ms; load 268 ms | 800 ms | pass |
| Sign-in FCP, Lighthouse mobile, median of 5 | 0.65 s | 1.5 s | pass |

The following day's scheduled gate and the integration suite stayed green; the API log was
silent at `Warning` during the runs. The 24-month range is the widest the report handler accepts.

### Capacity benchmark: 100 concurrent readers

`VUS=100` overrides the 50-VU default of `reads.js` (`DURATION=5m`, same 4 vCPU / 8 GB VM).
It is a capacity measure with its own acceptance bar: **p95 <= 600 ms, 0 failed requests and
throughput >= 250 req/s**. The 300 ms NFR-1.1 threshold stays tied to 50 VUs.

| Measurement | Run A | Run B | Acceptance |
| :--- | ---: | ---: | ---: |
| Requests in 5 min / throughput | 79,068 / 255 req/s | 81,120 / 262 req/s | >= 250 req/s |
| Failed requests | 0 | 0 | 0 |
| Overall latency | median 124 ms, p95 593 ms, max 2.35 s | median 121 ms, p95 553 ms, max 2.1 s | p95 <= 600 ms |
| Worst endpoints (p95) | `candidates.search` 1.03 s, `vacancies.list` 0.68 s | `candidates.search` 0.96 s, `vacancies.list` 0.59 s | reported |
| The other nine reads (p95) | 73–268 ms | 73–249 ms | reported |

Both runs pass the capacity bar. The profile's 300 ms thresholds are still crossed and that is
expected: they belong to 50 VUs. A one-minute sample with `vmstat` showed the 4 vCPUs saturated:
user 70–73 %, system 27–29 %, idle 0–1 %, run queue 42–54. Memory kept headroom: about 4.8 of
7.8 GiB free, PostgreSQL at 549 MiB, no swap. At twice the target concurrency the CPU is the
limit, not memory, and no request failed.

The ceiling sits in `candidates.search`: with 50,000 rows the substring filter is a sequential
scan. Aligning the query with the existing trigram index was tried and rejected: under RLS
PostgreSQL does not use an index qualifier for `ILIKE` (the operator is not leakproof), and the
`unaccent` variant switched to a parallel seq scan that lowered throughput (p95 1.48 s,
`candidates.search` 3.1 s). A btree `(tenant_id, full_name, id)` for an early `LIMIT` stop was
also ignored by the planner. Reaching 300 ms at 100 VUs would need a search projection or cache,
not an index tweak.

## Global search

The topbar search compares unaccented text with `ILIKE '%term%'`. The extension's `unaccent` is
`STABLE`, so it cannot back an expression index; the `SearchTrigrams` migration adds
`cantera_unaccent(text)` as `IMMUTABLE PARALLEL SAFE STRICT` and nine GIN `gin_trgm_ops` indexes:
candidate name and email (living rows), employee name, work email and number (active rows),
position title, unit name and the request and vacancy folios. `CanteraDbFunctions.Unaccent` maps
the query to the same function in EF Core.

On a 50,000-row synthetic candidate table with an accented name and a one-row substring match:

| Query | Plan | Execution |
| :--- | :--- | ---: |
| `cantera_unaccent(full_name) ILIKE '%garcia 4321%'` before the index | sequential scan, 50000 rows removed | 74.3 ms |
| the same query after the GIN index | bitmap index scan, 1 row | 0.57 ms |

The demo tenant has 90 candidates, so the planner correctly keeps the sequential scan there; the
index is for the volume the perf tenant describes, not for making a small table look fast.

## Defects the dataset found

The first pass found three defects at the seeded volume; all are fixed.

| Endpoint | Before | After | Change |
| :--- | ---: | ---: | :--- |
| `GET /reports/time-metrics` | 84.5 s, then HTTP 500 (range assertion) | 1.16 s p95 | entry into each stage is a dictionary lookup, not a scan of the history |
| `GET /reports/sla` | 92.1 s | 0.82 s p95 | same fix |
| `GET /requests` | 0.85 s with one user; 10.8 s p95 at 50 VUs | 241 ms p95 | approvals for the page in two queries; positions, units, roster and approvers read once and the chain built in memory |

Two write checks also surfaced concurrency gaps; both are now closed by the API exception handler,
which maps an unhandled PostgreSQL `23505` to `409 CONFLICT` instead of a 500:

- Two uploads to the same candidate and document type at the same instant can violate
  `candidate_document_current`; the losing call now answers `CONFLICT`.
- Two uploads of identical bytes at the same instant can violate `stored_file_content`; the
  losing call now answers `CONFLICT` as well.

The `CandidateDocumentUploadTests` case runs four concurrent identical uploads and asserts that
every answer is `200` or `409`, never `500`.

The 24-month pass also caught a seed inconsistency: candidates and contracts reach 729 + 25 days
back, while the ten vacancy requests were dated 420 days back, so `time-to-fill` and
`time-metrics` tried to count business days between a contract and an approval that happened
later and answered 500. The ten requests now sit at 780 days, older than every seeded contract;
the reports answer 200 over the full range.

## Open items

1. **WSL enforces the budget, not a second physical box.** The 2026-12-14 pass ran in the capped
   WSL2 VM; the API and PostgreSQL share its 4 vCPU / 8 GB, but the host disk and kernel still
   back it. A dedicated 4/8 machine remains the final hardware certificate if a client asks for
   one; the 2026-12-09 laptop pass stays as a floor.

## Files

| Path | Purpose |
| :--- | :--- |
| [`scripts/perf/seed.sql`](../scripts/perf/seed.sql) | Reset and bulk-load the `perf` tenant |
| [`scripts/perf/role.sql`](../scripts/perf/role.sql) | `cantera_app`, the non-superuser runtime role |
| [`scripts/perf/refresh.ps1`](../scripts/perf/refresh.ps1) | Windows: provision (optional), reset, seed, export fixtures |
| [`scripts/perf/db.sh`](../scripts/perf/db.sh) | WSL/Linux twin of `dev-db.ps1` |
| [`scripts/perf/refresh.sh`](../scripts/perf/refresh.sh) | WSL/Linux twin of `refresh.ps1` |
| [`scripts/perf/publish.sh`](../scripts/perf/publish.sh) | Build the SPA and publish the self-contained Linux API |
| [`scripts/perf/api.sh`](../scripts/perf/api.sh) | Run the published API as `cantera_app`, TLS, logging off |
| [`scripts/perf/gate.sh`](../scripts/perf/gate.sh) | The scheduled gate: seed, publish, run `reports.js` and `pipeline.js` |
| [`.github/workflows/perf.yml`](../.github/workflows/perf.yml) | Weekly schedule and manual dispatch for the gate |
| [`scripts/perf/wslconfig.example`](../scripts/perf/wslconfig.example) | 4 vCPU / 8 GB for the WSL distro |
| [`scripts/perf/k6.ps1`](../scripts/perf/k6.ps1) | Run a profile with native k6, or the image, and collect the summary |
| [`perf/k6/reads.js`](../perf/k6/reads.js) | NFR-1.1 and NFR-2.5 |
| [`perf/k6/writes.js`](../perf/k6/writes.js) | NFR-1.2 |
| [`perf/k6/pipeline.js`](../perf/k6/pipeline.js) | NFR-1.3 |
| [`perf/k6/reports.js`](../perf/k6/reports.js) | NFR-1.4 |
| [`perf/chart.mjs`](../perf/chart.mjs) | NFR-1.7 |

`perf/data/` and `perf/results/` are generated and ignored.
