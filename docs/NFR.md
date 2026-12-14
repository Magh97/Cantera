# Non-functional requirements

A target with a number, a unit and a measurement method. Everything else is a wish.

Group-level traceability is the convention: [`TRACEABILITY.md`](TRACEABILITY.md) maps each group to its verification method, not each leaf.

**Related:** [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`OPERATIONS.md`](OPERATIONS.md) · [`SECURITY.md`](SECURITY.md) · [`TASKS.md`](TASKS.md)

---

## NFR-1 — Performance

| ID | Target | Measurement |
| :--- | :--- | :--- |
| NFR-1.1 | Read endpoints p95 ≤ 300 ms at 50 concurrent users | k6 load profile over the 12 most-used reads, 5-minute run, p95 from the summary |
| NFR-1.2 | Write endpoints p95 ≤ 500 ms at 20 concurrent users | k6 write profile over request creation, stage move and document upload registration |
| NFR-1.3 | Pipeline view ≤ 800 ms with 300 applications in one vacancy | Seeded fixture of 300 applications; server timing header on `GET /vacancies/{id}/pipeline` |
| NFR-1.4 | Every report ≤ 2 s for a 24-month range and 50,000 candidates | Seeded fixture; measured on the report endpoint, p95 of 20 runs |
| NFR-1.5 | A CV received by mail appears in the queue within 2 minutes | Mailbox poll interval plus processing; measured by sending a message and timing its appearance |
| NFR-1.6 | First contentful paint ≤ 1.5 s on the installation LAN | Lighthouse mobile profile against the tenant host, median of 5 runs |
| NFR-1.7 | The org chart renders in ≤ 800 ms in each of its three modes with 500 positions | Seeded fixture of 500 positions and 400 holders; p95 of 20 renders per mode, measured on the client |

## NFR-2 — Capacity and scale

| ID | Target | Measurement |
| :--- | :--- | :--- |
| NFR-2.1 | One vacancy supports 1,000 candidates without degrading the pipeline beyond NFR-1.3 | Seed 1,000 applications; run the pipeline timing |
| NFR-2.2 | One tenant supports 50,000 candidate records | Seed and query; the candidate list endpoint stays within NFR-1.1 |
| NFR-2.3 | The hosted deployment supports 200 tenants with 20 concurrent users each | Schema and connection-pool test with a synthetic tenant multiplier; no per-tenant process |
| NFR-2.4 | 10 GB of stored files per tenant, 15 MB per file | Storage quota check rejects the write past the quota with `STORAGE_QUOTA_EXCEEDED` |
| NFR-2.5 | 50 concurrent signed-in users per single-tenant installation | k6 run with 50 sessions against a 4 vCPU / 8 GB host |

## NFR-3 — Availability and recovery

| ID | Target | Measurement |
| :--- | :--- | :--- |
| NFR-3.1 | RPO ≤ 24 h, RTO ≤ 8 h | Timed restore rehearsal from the last nightly dump; logged in [`OPERATIONS.md`](OPERATIONS.md) |
| NFR-3.2 | 99% availability during business hours for a single-tenant install | Monthly calculation from the health probe log; downtime counted in minutes |
| NFR-3.3 | The restore is rehearsed before the first client and quarterly afterwards | Dated entry in the rehearsal log with duration and recovered row counts |
| NFR-3.4 | A failed SMTP server does not block any process transition | Stop the SMTP host; move a candidate through three stages; the transitions succeed and the notifications stay queued as `failed` |

## NFR-4 — Security

| ID | Target | Measurement |
| :--- | :--- | :--- |
| NFR-4.1 | TLS 1.2 or higher on every non-loopback connection | TLS scan against the installed host; a TLS 1.0 handshake is refused |
| NFR-4.2 | Passwords stored with Argon2id, memory = 64 MiB, iterations = 3, parallelism = 4 (12 to 128 characters) | Configuration assertion in a test reading the hasher options |
| NFR-4.3 | A refresh token is single-use; reuse revokes the family | Automated test: rotate once, replay the old token, assert `UNAUTHORIZED` and a revoked family |
| NFR-4.4 | Cross-tenant reads return zero rows, proved with two tenants | Automated isolation test issuing the same unfiltered query under both tenant sessions |
| NFR-4.5 | Every upload is type-sniffed, size-capped and stored outside the web root | Test with a renamed executable and a 20 MB file; both rejected, neither present in storage |
| NFR-4.6 | SMTP credentials and license keys are encrypted at rest | Reading the column yields ciphertext; the key is not in the database |
| NFR-4.7 | The audit log rejects UPDATE and DELETE | Database test asserting the trigger raises an error |

## NFR-5 — Data protection and privacy

| ID | Target | Measurement |
| :--- | :--- | :--- |
| NFR-5.1 | Every candidate carries the privacy notice version and acceptance timestamp | Schema is non-nullable; an insert without them fails |
| NFR-5.2 | Default retention is 24 months from the last interaction | The sweep dry-run reports the exact set it would anonymize for a seeded fixture |
| NFR-5.3 | An erasure request is completed within 30 days and is recorded | Audit entry plus a test that anonymizes and verifies no identifying field remains |
| NFR-5.4 | A data export is produced within 5 business days of the request | Manual procedure in [`OPERATIONS.md`](OPERATIONS.md), timed on a seeded tenant |
| NFR-5.5 | No personal data appears in application logs | Log scan for email, phone and name patterns; zero matches over a full flow run |

## NFR-6 — Operability

| ID | Target | Measurement |
| :--- | :--- | :--- |
| NFR-6.1 | A clean install takes under 60 minutes, excluding the database install | Timed install on a clean host following the runbook |
| NFR-6.2 | An update takes under 30 minutes and has a tested rollback | Timed update and rollback on a copy of a real database |
| NFR-6.3 | Logs are structured and carry a correlation ID per request | Sample log line parsed as JSON with the correlation field present |
| NFR-6.4 | The application starts without outbound internet access | Start with egress blocked; sign-in, a stage move and a document upload succeed |
| NFR-6.5 | Backup destination and hour are configurable without a rebuild | Change the setting, restart the service, observe the next dump in the new destination |

## NFR-7 — Usability and accessibility

| ID | Target | Measurement |
| :--- | :--- | :--- |
| NFR-7.1 | WCAG 2.2 level AA on every screen | axe-core run on each screen in the automated suite; zero serious or critical findings |
| NFR-7.2 | The full request-to-contract flow is completable with the keyboard alone | Manual walkthrough with the pointer disconnected, recorded in the v0.1 closure log |
| NFR-7.3 | Creating a headcount request takes ≤ 5 minutes for a trained recruiter | Timed walkthrough with a real template, median of 3 |
| NFR-7.4 | A screening decision takes ≤ 2 minutes per candidate | Timed walkthrough over 10 candidates from the queue |

## NFR-8 — Maintainability and portability

| ID | Target | Measurement |
| :--- | :--- | :--- |
| NFR-8.1 | Critical-path code coverage ≥ 80% | Coverage report scoped to approval, stage transition, contract registration and isolation |
| NFR-8.2 | Every endpoint in the contract has a contract test | Test inventory compared against the OpenAPI operation list; a missing operation fails the build |
| NFR-8.3 | No provider-specific API in the application core | Dependency review; storage, email and signature sit behind interfaces |
| NFR-8.4 | One self-contained binary plus a PostgreSQL instance is the whole runtime | Deploy on a host with no .NET runtime installed; the service starts |
| NFR-8.5 | A module cannot read another module's tables directly | Architecture test over the data-access layer; a cross-module table reference fails the build |

---

## Targets deliberately not set

| Not a target | Why |
| :--- | :--- |
| Sub-100 ms p95 on writes | Would drive premature optimisation on a system whose bottleneck is the recruiter, not the database |
| 99.9% availability | A single-tenant install on a client's server cannot promise it; promising it would be a lie in a contract |
| Horizontal scaling of the application tier | The capacity target (NFR-2.3) is met with a shared database and pooled connections; a second tier would add operational cost with no user |
| Support for browsers older than the last two versions | Removes a large compatibility matrix for an internal tool on managed machines |
| Real-time multi-user collaboration on one vacancy | Two recruiters rarely edit the same vacancy at the same second; optimistic concurrency with a version field is enough |
| Full offline mode | The single-tenant install already runs on the client's LAN; a laptop that loses the network is not a supported scenario |
