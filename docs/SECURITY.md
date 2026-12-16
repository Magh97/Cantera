# Security design

Assets, threats with residual risk, controls by layer, and the gaps that are deliberately open with a date to close them. A security section without gaps is a claim nobody believes.

**Related:** [`ARCHITECTURE.md`](ARCHITECTURE.md) · [`SCHEMA.md`](SCHEMA.md) · [`OPERATIONS.md`](OPERATIONS.md) · ADR [`0002`](adr/0002-tenancy-single-schema-rls.md), [`0003`](adr/0003-contract-as-recorded-evidence.md), [`0005`](adr/0005-licensing-offline.md)

---

## 1. Assets

| Asset | Where it lives | Why it matters |
| :--- | :--- | :--- |
| Candidate personal data (name, email, phone, CV) | `candidate`, `stored_file` | Legal obligation under the privacy notice; a leak is a reportable incident |
| Hiring decision history | `request_approval`, `stage_transition`, `audit_log` | Proof that a decision was made by the right person; the defence against a discrimination or favouritism claim |
| Signed contracts and hiring documents | `contract`, `hiring_document`, storage | Legal evidence; tampering changes what was agreed |
| Employee roster | `employee` | Names, positions and terminations of current staff |
| Credentials | `user_account.password_hash`, `refresh_token` | Account takeover |
| SMTP and mailbox secrets | `tenant_setting.*_secret_enc` | Sending mail as the company; reading its inbox |
| License | `license` | Commercial control, not a security boundary (section 5) |

## 2. Threat model

Likelihood and impact are H, M or L. Residual risk is what remains after the controls in section 3.

| # | Threat | Actor | L | I | Control | Residual |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T1 | A query returns another tenant's candidate | Bug or curious user | M | H | `tenant_id` on every table, RLS policy, isolation test with two tenants | L |
| T2 | A malicious file uploaded as a CV executes | External sender | M | H | Content sniffing, allow list, 15 MB cap, storage outside the web root, never opened by the server, optional ClamAV scan over INSTREAM before writing (G1, fail-closed) | L |
| T3 | Stolen access token used from another machine | Attacker with a token | M | H | 8 h lifetime, refresh rotation with family revocation, IP logged, no token in URL | M — an XSS would defeat it |
| T4 | Credential stuffing on the login | External | H | M | Argon2id, lockout after 5 attempts, 15-minute window, uniform error | M |
| T5 | An administrator edits a decision silently | Insider | L | H | Append-only audit log enforced by the database; role changes audited; daily signed digest chained outside the database (G4); deactivating an account or erasing a candidate needs a second administrator (G3) | M - no dual control on the business decision itself |
| T6 | A signed contract is replaced after registration | Insider with DB access | L | H | Content hash stored and recomputed on read | M — an actor with DB and storage access can re-hash |
| T7 | PII leaks through logs | Developer mistake | M | M | Structured logging whitelist, test that scans logs for email and phone patterns (NFR-5.5) | L |
| T8 | Backup leaves the client's premises | Insider or theft | L | H | Backup destination is the client's; the runbook recommends an encrypted volume | M — outside our control |
| T9 | Mailbox flood or a 2 GB attachment | External | M | L | Size cap before download, message deduplication, queue backpressure, poll interval | L |
| T10 | SMTP credentials read from the database | Insider with DB read | L | M | Encrypted at rest with a key outside the database | M — same host |
| T11 | Phishing the candidate from a spoofed sender | External | M | M | Client's SPF and DKIM are documented as a prerequisite; sender is the client's domain | M — the client owns DNS |
| T12 | Licence bypass | Customer | M | L | Signed file, offline validation | H — accepted; it is a commercial control |
| T13 | Rejected candidate data kept past retention | Negligence | M | M | Retention sweep, erasure endpoint, report of processed records | L |
| T14 | A manager reads a candidate of another unit | Insider | M | M | Role plus unit scope on lists; a Reclutador sees only vacancies they own unless granted | M — a shared recruiting team is legitimate |

## 3. Controls by layer

### 3.1 Network

| Control | Implementation |
| :--- | :--- |
| TLS | Terminated by Kestrel in the binary, TLS 1.2 and 1.3 only, HSTS on HTTPS outside development |
| Headers and limits | CSP with `style-src 'self'` (no inline styles, S-13), HSTS, `nosniff`, `frame-ancestors`, `referrer-policy`; rate limit per address on anonymous auth (120/min by default, `Auth:RateLimit:PermitLimit`), per-user windows on search/reports/exports/uploads and body cap of 20 MB (S-11); account lockout per account |
| Exposure | Single-tenant install listens on the LAN only; no port forward is documented and none is supported |
| Hosted mode | Reverse proxy with per-tenant host, no shared cookie domain, rate limit per IP at the proxy; the application also limits anonymous auth |
| Outbound | The application needs no outbound connection; SMTP and IMAP are explicit exceptions configured by the client |

### 3.2 Host

| Control | Implementation |
| :--- | :--- |
| Service account | The service runs as a dedicated least-privilege account, not LocalSystem or root |
| File permissions | Storage root writable only by the service account; not under the web root |
| Database | Not exposed beyond localhost unless the client's DBA requires it, with its own credentials |
| Database role | The API and the worker connect as `cantera_app`, `NOSUPERUSER NOBYPASSRLS`, so RLS is enforced on request traffic; the owner connection is read only by migrations and the administrative commands, and the installer creates the runtime role with a generated password |
| Updates | The OS and PostgreSQL patch cadence is in the runbook; the application update is a versioned package (SYS-04) |

### 3.3 Application

| Control | Implementation | Requirement |
| :--- | :--- | :--- |
| Authentication | Argon2id (64 MiB, 3 iterations), 12 to 128 character passwords, uniform error, lockout with a fixed window | IAM-01, IAM-02 |
| Session | 8 h access token whose refresh family must still be live on every request (S-06: logout, reset and password change revoke it at once); single-use refresh; family revocation on replay; a temporary password only reaches the profile, sign-out, MFA enrollment and the password change (S-08) | IAM-07 |
| Portal session | Portal token signed with the access id of its link; reissuing the link, expiring or locking the identity stops the old token at once (S-06) | V2-013 |
| URL secrets | S-14. The OIDC callback ticket/error and the portal access id travel in the URL fragment (`#`), which the browser never sends to the server or reverse-proxy request logs; the SPA reads them and strips them from the address bar. Legacy `?acceso=` links remain accepted and stripped the same way | IAM-08, V2-021 |
| MFA | TOTP code accepted once per time step (the account remembers the last accepted step); the challenge ticket is single-use by its `jti`; a replayed code or challenge is refused (S-07) | IAM-09 |
| Authorization | Endpoint metadata resolved against the permission matrix; an inventory test fails on a route without a role | IAM-05 |
| Destructive administrator actions | G3. Deactivating a user account or erasing a candidate creates an `admin_approval` request; only a different administrator can claim it with a conditional update (one decision can win, and the requester never can), and only after the claim is the action executed; a failed execution releases the claim back to pending. A rejection keeps the target untouched; request, decision and release are audited. The second signature is account-based (residual G3-R) | IAM-03, CAN-05, AUD-01 |
| Tenancy | Session-derived tenant, `set local`, RLS | TEN-04 |
| Input validation | One validator per request, allow list, length caps | All |
| Upload | Content sniffing, extension allow list, size cap, quarantine status until accepted; the stored MIME is detected from the bytes (PDF/DOCX/ODT) and the client Content-Type is ignored (S-12); request bodies are capped at 20 MB before multipart parsing (S-11); optional ClamAV malware scan over INSTREAM before any byte reaches storage (`Antivirus:Enabled=true`, `Antivirus:Host`, `Antivirus:Port` default 3310, `Antivirus:TimeoutSeconds` default 10): an infected file, timeout, connection or protocol failure refuses with `FILE_REJECTED` (G1) | CVS-06 |
| Directory (OIDC) | Issuer, discovery, token and JWKS URLs must be https (http loopback only with the development switch) and resolve to public addresses unless the operator allowlists the host in `Auth:Oidc:AllowedPrivateHosts`; metadata/private/link-local/loopback addresses are refused, redirects are disabled, responses are capped at 1 MB and the discovery `issuer` must match the configured issuer (S-09) | IAM-08 |
| Availability | Per-user fixed windows for search (120/min), reports (60/min), exports (30/min) and uploads (30/min), configurable under `RateLimit:*`; the Npgsql pool is capped below `max_connections` (40 by default, `Database:MaxPoolSize`); connection saturation and transient database failures answer 503 `DATABASE_UNAVAILABLE` with a Retry-After (S-11) | NFR-1, NFR-4 |
| Output | No raw HTML from user data; the offer letter template escapes every variable | OFF-05 |
| Audit | Every critical action, immutable at the database; a signed daily digest per tenant and closed UTC day is written outside the database (G4) | AUD-01, AUD-03 |
| Supply chain | Locked NuGet and npm lockfiles; weekly Dependabot updates; NuGet vulnerable-package audit and `npm audit --audit-level=high` blocking the build plus a weekly scheduled audit workflow (S-16) | NFR-8 |
| Errors | No stack trace, no SQL, no internal path in a response | API |

### 3.4 Data

| Control | Implementation |
| :--- | :--- |
| Encryption in transit | TLS for HTTP, IMAP and SMTP where the server supports it |
| Encryption at rest | Secrets encrypted per tenant with AES-256-GCM; file bytes encrypted with AES-256-GCM and a per-tenant key derived from the same key ring (`Secrets:Key` / `Auth:SigningKey` and `Secrets:PreviousKeys`), with the storage key and tenant as associated data; health free text, numeric answers and procedure notes/logs encrypted per row (`enc:v1:` / `num:v1:`); candidate phone and profile address/emergency contact encrypted per row (`enc:v1:`, G7); rows written before encryption stay readable and are rewritten on the next write. The database volume and dumps rely on the client's disk encryption (G5) |
| Minimisation | The roster holds no salary, no national ID, no home address; the candidate holds only what the process needs |
| Retention | 24 months default, per-tenant override, sweep with a report |
| Erasure | Anonymisation that keeps the decision history with an anonymous actor |
| Candidate identifiers | V2-025 and S-05. CURP and NSS are stored as AES-256-GCM ciphertext; the deterministic check is HMAC-SHA-256 with a key from the same key ring (`h1:` + base64url), so a dump without the key cannot test a CURP against the hash. A legacy SHA-256 hex row still verifies once and is rewritten on the next successful portal sign-in. Every response and log uses a mask; only the RH record use case opens the ciphertext, and the portal never receives the stored value |
| Key rotation | V2-025. `Secrets:Key` protects new values; `Secrets:PreviousKeys` (comma or semicolon separated) opens the rows written with an older key, including the HMAC identifier hashes. A rotated deployment keeps the old key in `PreviousKeys` until every row and file has been written again |
| Backups | Dump plus files; the runbook states what is inside and where it goes |
| Health and audit logs | V2-040 and S-10. The health access/procedure logs and the audit log are append-only: UPDATE is always refused; DELETE is allowed only to the role that owns the table (the owner connection used by the platform tenant-deletion command and the development reset), never to `cantera_app`. The old session flags `app.allow_health_delete` and `app.allow_audit_delete` no longer bypass the triggers |

**Audit digest (G4).** The worker writes one JSON digest per tenant and closed UTC day under `<Storage:Root>/.audit-digests/<tenantId>/<yyyy-MM-dd>.json`, chained to the most recent earlier digest and signed with a keyed HMAC-SHA-256 from the key ring (domain `cantera-audit-digest-v1:`, signature in lowercase hex; `Secrets:PreviousKeys` keeps old digests verifiable after a rotation). The chain hash covers the tenant, day bounds, previous digest and every row in `(occurred_at, id)` order, so deleting or editing rows after the digest no longer reproduces it, removing a digest leaves a gap in the chain and editing a digest breaks its signature. The job catches up missed days in order and never rewrites an existing file. Before chaining a new or existing digest it verifies the signature, the day/tenant binding and the previous day's chain link; a forged file, a deleted day in the chain or a broken link stops the worker instead of being adopted. It detects tampering that does not control both the database and the digest directory plus the key; an attacker with all three can rebuild the chain, which is why the storage backup and the key ring are kept off-host. The digest directory travels inside the storage backup and is excluded from tenant exports; verification steps are in [`OPERATIONS.md`](OPERATIONS.md) §2.8.

**Framework DataProtection keys (S-15).** When the TLS certificate is installed, the API persists the ASP.NET Core DataProtection key ring under `<Storage:Root>/.dataprotection` and wraps it with the RSA certificate (`ProtectKeysWithCertificate`), so the keys are neither ephemeral nor stored in clear. The application does not keep its own secrets there; the keys only cover framework facilities that might use them. Losing the certificate makes that ring unreadable, which is acceptable because no business data depends on it.

**Rotating the data key (V2-025, S-01, S-02).** Generate a new `Secrets:Key`, move the current one to `Secrets:PreviousKeys` and restart the API. Reads continue because the secret protector, the file cipher and the protected health values try the primary key and then the previous ones; every candidate profile, stored file and health value written after the restart uses the new key. Files already on disk stay readable with the old key and are re-encrypted only if they are written again, so keep the previous key until the storage files and rows have been rewritten or until a separate re-encryption job runs, then remove it. A lost key makes its rows and files unreadable: back it up with the same care as the database, and never inside the database dump. The audit digest signature uses the same key ring; keep the old key in `PreviousKeys` while older digest files still need verification.

### 3.5 Human

| Control | Implementation |
| :--- | :--- |
| Privacy notice | Versioned, accepted before a candidate exists, evidence stored |
| Least privilege | Six roles; a Reclutador cannot approve, an Aprobador cannot edit a template, and the Gerente de RH assigns without administering accounts |
| Offboarding | Deactivation revokes the session on the next request; authorship is preserved |
| Support access | No remote session by default; a support session is a client-initiated screen share, and any impersonation is out of scope for v1.0 |

## 4. Declared gaps

Open on purpose, each with the date and the trigger that closes it.

| # | Gap | Risk accepted | Close when |
| :--- | :--- | :--- | :--- |
| G2 | No token binding or DPoP | A stolen bearer token works from any IP | Not planned; revisit if a hosted tenant requires it |
| G3-R | Dual control is account-based, not identity-backed | A single administrator who can create, reset or re-role another administrator account can satisfy the second signature alone; administrator lifecycle changes are not in the approval queue | Hosted tenants with more than 50 users: require administrator lifecycle approval or identity-backed step-up (WebAuthn/IdP); until then administrator MFA and audit are mandatory |
| G5 | Backup encryption depends on the client's disk | Storage files and sensitive database columns travel encrypted, but the `pg_dump` carries candidate names, emails, business data and any legacy plaintext PII; the key ring lives on the host. Application-level dump encryption was evaluated and deliberately left to the encrypted destination: native `pg_restore` stays compatible and the client owns the backup medium | The runbook requires an encrypted volume; the product does not encrypt the dump or enforce it |
| G6 | Licence validation is offline and bypassable | A determined customer can patch the binary | Never closed; it is a commercial control, not a security boundary (ADR-0005) |
| G8 | No WAF or bot protection | The single-tenant install has no public surface; the hosted mode relies on the proxy | Hosted mode only, with the provider's WAF; proxy/WAF guidance in [`OPERATIONS.md`](OPERATIONS.md) §2.5 and starting configuration in [`deploy/nginx/cantera.conf.example`](../deploy/nginx/cantera.conf.example) |
| G9 | SMTP and IMAP secrets share the host with the application key | Root on the host reads both | Accepted for on-premise; hosted mode uses a managed secret store |

## 5. What this design does not protect against

| Not protected | Why |
| :--- | :--- |
| A malicious database administrator | The database is the last line of defence and the DBA is above it |
| A compromised client workstation | The browser is the client's responsibility; the product does not install an agent |
| Physical access to an unlocked session | The product has no screen lock; the operating system does |
| A candidate lying on the questionnaire | The product records answers; verification is the interviewer's job, and the red flag exists for that reason |
| A recruiter discriminating and hiding it in the notes | The audit trail shows who decided and when; it cannot show why in their head |

## 6. Incident response

| Step | Owner | Artefact |
| :--- | :--- | :--- |
| Detect | Client's IT or the author | Health probe, failed-login alert, user report with the correlation ID |
| Contain | Author | Disable the affected account, rotate the SMTP secret, revoke token families |
| Assess | Author | Audit query by correlation ID and date range; which candidate or contract records were read |
| Notify | Client | The client notifies data subjects; the product provides the affected record list and the timeline |
| Fix | Author | Patch, versioned update package, and a note in the gap table if the fix closes a gap |

The product's contribution to an incident is evidence, not a press release. The evidence exists because the audit log records the actor, the entity, the before and after, the IP and the correlation ID — and because it cannot be edited.
