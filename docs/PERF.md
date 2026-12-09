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

Dates are relative to the run. Candidates are created inside the last 365 days so the report
cohort is all 50,000; the contract trail covers the same window.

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

Run one profile through the official image without a bind mount (Docker Desktop mounted the
repository subfolder as empty in this environment; the helper copies `perf/` into the
container instead):

```powershell
.\scripts\perf\k6.ps1 writes.js
.\scripts\perf\k6.ps1 reads.js -Env @{ DURATION = '1m' } -Summary
```

`-Summary` writes `perf/results/<profile>.json`. With a local k6 binary the same profiles run
directly:

```bash
k6 run perf/k6/reads.js --summary-export=perf/results/reads.json
```

The profiles are ordered: run `refresh.ps1` before `writes.js` so the 10,000 cards start in
Received and every move is a valid transition. A second run without a refresh answers 409 on
the cards the first run already moved; that is the state machine working, not a load failure.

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

Taken 2026-12-09. API `Debug`, PostgreSQL 18 in Docker on the same host, request logging at
`Warning`, one API process. The machine is below the 4 vCPU / 8 GB target, so treat these as a
floor, not a certificate.

| Measurement | Result | Target | Status |
| :--- | ---: | ---: | :--- |
| Writes, 20 VUs, 30 s, 1,777 operations | p95 61 ms, 0 failed | 500 ms | pass |
| Pipeline, 10 VUs, 1,000 cards | p95 150 ms | 800 ms | pass |
| Reports, 20 iterations: time metrics | p95 1.20 s | 2 s | pass |
| Reports: SLA | p95 0.80 s | 2 s | pass |
| Reports: funnel / sources | p95 0.42 s / 0.31 s | 2 s | pass |
| Reports: the other five | p95 15–155 ms | 2 s | pass |
| Org chart, 20 renders: table / tree / graph | p95 113 / 98 / 42 ms | 800 ms | pass |
| Sign-in FCP, Lighthouse mobile | 0.60 s | 1.5 s | pass |
| Reads, 50 VUs, 15 s | **p95 10.8 s on `/requests`; 255 ms–1.5 s on the rest; 8 of 12 above 300 ms** | 300 ms | **fail** |

The read profile is red. The detailed table is in the k6 summary; the dominant endpoint is
`GET /requests` at ~10.8 s p95 under 50 concurrent users (0.85 s with one user). It is not a
database problem: the handler walks every pending request and asks for its approvals and its
approval chain one request at a time, so 63 pending requests become ~190 round trips per call,
and 50 concurrent callers queue behind them. In an earlier pass that mixed the reports into the
same 50-VU pool, `/auth/me` reached 1.16 s; the reports now have their own profile, so the
contention left is the list itself. The fix is to batch the approvals and resolve the chain once
per unit; it is not in this change.

## Defects the dataset found

Two reports did not finish at 50,000 applications. Both were the same mistake: for every stage
exit, the handler filtered the whole stage-transition history in memory, so the cost was
quadratic in the number of applications.

| Report | Before | After | Change |
| :--- | ---: | ---: | :--- |
| `GET /reports/time-metrics` | 84.5 s, then HTTP 500 (range assertion) | 1.2 s p95 | entry into each stage is a dictionary lookup, not a scan of the history |
| `GET /reports/sla` | 92.1 s | 0.8 s p95 | same fix |

Two write checks also surfaced concurrency gaps that are still open:

- Two uploads to the same candidate and document type at the same instant can violate
  `candidate_document_current` and answer 500. The write profile uses a distinct candidate per
  iteration; the API still needs to map `23505` to 409.
- Two uploads of identical bytes at the same instant can violate `stored_file_content` and
  answer 500. The profile sends distinct bytes per iteration; the same mapping is missing.

Neither is a load failure; both are the unhandled unique violation already listed as open debt.

## Open items

1. **`GET /requests` is O(pending requests) round trips.** Batch `ApprovalsAsync` and cache the
   resolved chain per unit. Until then NFR-1.1 is not met on a backlog of this size.
2. **NFR-1.4 says a 24-month range; `ReportHandlers.Range` refuses anything over 366 days.**
   The seed keeps the 50,000 candidates inside the accepted year so the report is measured at
   the documented volume. Either the NFR or the cap has to move; today they disagree.
3. **Numbers depend on the host.** A separate database instance and a Release build on the
   target 4 vCPU / 8 GB machine are required for a number that can be published.
4. **CI has no performance gate yet.** A scheduled job can run `reports.js` and `pipeline.js`
   (short, deterministic) and fail on a p95 regression; the read profile needs the dedicated
   host first.

## Files

| Path | Purpose |
| :--- | :--- |
| [`scripts/perf/seed.sql`](../scripts/perf/seed.sql) | Reset and bulk-load the `perf` tenant |
| [`scripts/perf/role.sql`](../scripts/perf/role.sql) | `cantera_app`, the non-superuser runtime role |
| [`scripts/perf/refresh.ps1`](../scripts/perf/refresh.ps1) | Provision (optional), reset, seed, export fixtures |
| [`scripts/perf/k6.ps1`](../scripts/perf/k6.ps1) | Run a profile through the k6 image and collect the summary |
| [`perf/k6/reads.js`](../perf/k6/reads.js) | NFR-1.1 and NFR-2.5 |
| [`perf/k6/writes.js`](../perf/k6/writes.js) | NFR-1.2 |
| [`perf/k6/pipeline.js`](../perf/k6/pipeline.js) | NFR-1.3 |
| [`perf/k6/reports.js`](../perf/k6/reports.js) | NFR-1.4 |
| [`perf/chart.mjs`](../perf/chart.mjs) | NFR-1.7 |

`perf/data/` and `perf/results/` are generated and ignored.
