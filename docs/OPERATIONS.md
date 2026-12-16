# Operations

Install, update, back up, restore, monitor and recover. A runbook is written for the person who is tired at 11 p.m. and has not read the architecture.

**Related:** [`ARCHITECTURE.md`](ARCHITECTURE.md) · [`SECURITY.md`](SECURITY.md) · [`SCHEMA.md`](SCHEMA.md) · [`NFR.md`](NFR.md) · ADR [`0005`](adr/0005-licensing-offline.md)

---

## 1. Deployment models

| Model | Host | Database | Storage | Who operates |
| :--- | :--- | :--- | :--- | :--- |
| **Single-tenant on-premise** | Client's server, Windows Server or Linux | PostgreSQL on the same host | Local volume outside the web root | Client IT, with this runbook |
| **Hosted multi-tenant** | Our server, reverse proxy per tenant host | One PostgreSQL with RLS | S3-compatible bucket with a tenant prefix | The author |

The application is one self-contained binary. No Docker, no runtime, no Node on the client's machine (ADR-0001).

## 2. Install on a clean host

Target: under 60 minutes, excluding the PostgreSQL install (NFR-6.1).

| # | Step | Verify |
| :--- | :--- | :--- |
| 1 | Install PostgreSQL 18; create the database and a login with `CREATEDB` and `CREATEROLE` (it owns the database and tables, runs migrations and creates/refreshes `cantera_app`) | `psql -c "select version()"` |
| 2 | Extract the package (`cantera-<version>-<runtime>.zip`) to `C:\Cantera` or `/opt/cantera` and copy the PFX to `certs/cantera.local.pfx` | `manifest.json`, `Cantera.Api(.exe)`, `worker/` and `certs/` are present |
| 3 | Run the installer with the connection string and the certificate password; it creates or refreshes `cantera_app`, applies the pending migrations with the owner connection, writes `appsettings.Production.json` with the runtime connection only, certificate, storage, tenant and signing key, creates `data/storage`, `data/backups` and `license/`, and registers the daily backup | `scripts/install.ps1 -ValidateOnly` or `CANTERA_INSTALL_CHECK=1 scripts/install.sh` prints the plan without changes |
| 4 | The installer registers `Cantera` and `Cantera.Worker`, starts the API and waits for readiness before the worker | `sc query` or `systemctl status` shows both running; `GET /health/version` returns the manifest version |
| 5 | Kestrel terminates TLS with the certificate, so a reverse proxy is optional and only used when the client already runs one | `curl https://<host>/api/v1/health/live` answers 200 with a valid chain |
| 6 | Provision the tenant and its first administrator with the packaged worker | Sign-in works and `GET /auth/me` lists Administrador |
| 7 | Activate the licence file from the Administración screen, or place it at `License:Path` | `GET /license` shows seats and expiry |
| 8 | Import the staff roster from CSV and configure SMTP and the mailbox | A test send arrives; a test poll returns zero new messages |

**Rollback of a failed install** is "delete the database, the service and the storage directory". Nothing else exists yet.

### 2.1 The licence file

`License:Path` points at the signed file, default `license/license.json` beside the binary. The file is an envelope of two base64 values: a payload with `tenant`, `seats`, `issuedOn` and `expiresOn`, and an ECDSA P-256 signature over those exact payload bytes. Verification is local and always; no endpoint is contacted for it.

Without a file the installation is **unlicensed** and sign-in stays open, so the first administrator can activate one. With a file that is expired, tampered, unsigned or issued for another tenant, **sign-in is refused with `LICENSE_INVALID`** before the credentials are read, while an already signed-in session keeps working.

`POST /license/activate` verifies the document, writes it to `License:Path` and records the serial, the seats, the dates and the signature in the `license` table with an audit entry. An expired file is recovered by replacing it on disk or from an open administrator session; a fresh install activates through the screen with no file present.

### 2.2 The package

`scripts/publish.ps1` writes `artifacts/cantera-<version>-<runtime>.zip`. It carries the API as one self-contained binary, `wwwroot/`, `worker/Cantera.Worker` and `manifest.json`: the product version, the schema (the last migration the binary knows), the runtime, the build instant and a SHA-256 for every file. Each runtime is published into an empty folder, the development settings file is removed, and a `appsettings.Production.json` in the output aborts the publish (S-04), so a package never carries a host key or an owner credential from an earlier rehearsal.

On start the binary reads `__EFMigrationsHistory` and compares it with the migrations it carries. An applied id it does not know stops startup with **`SCHEMA_AHEAD`** before any migration runs; the update then restores the previous binary or installs the newer one. A database it cannot reach does not stop startup: readiness reports the outage.

### 2.3 Install with the installer

Windows, from an elevated shell:

```
Expand-Archive cantera-<version>-win-x64.zip C:\Cantera
Copy-Item cantera.local.pfx C:\Cantera\certs\
powershell -File C:\Cantera\scripts\install.ps1 -PublishPath C:\Cantera `
    -CertificatePassword <password> -ConnectionString "Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera"
```

Linux, as root:

```
unzip cantera-<version>-linux-x64.zip -d /opt/cantera
cp cantera.local.pfx /opt/cantera/certs/
CANTERA_CERTIFICATE_PASSWORD=<password> bash /opt/cantera/scripts/install.sh /opt/cantera \
    "Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera"
```

Both installers read `manifest.json`, refuse an incomplete package or a missing certificate, reject the development database password, and write `appsettings.Production.json` with the runtime connection only, the certificate, storage root, tenant and a generated signing key. Before writing the service configuration they call the packaged worker's `--ensure-runtime-role` to create or refresh `cantera_app` (`NOSUPERUSER NOBYPASSRLS`) with a generated password and then `--migrate` with the owner connection in the worker's environment only; the owner credential is removed before the API starts and is not written to the service file (S-03). They create `data/storage`, `data/backups` and `license/`, register the API and the worker, register the daily backup, start the API and wait for `/health/ready` before starting the worker. On Linux the backup unit reads the owner connection from root-only `/etc/cantera/backup.env` (mode 600), never from the world-readable unit file. On Linux the worker unit repeats the wait in `ExecStartPre`, so a boot or a restart also starts it only after the API is ready. On Windows the worker service depends on the API service. The worker keeps its own retry as the safety net, so an API restart later does not stop the queue. `install.ps1 -ValidateOnly` and `CANTERA_INSTALL_CHECK=1` print the plan without touching the services.

**Elevated rehearsal (T-145).** `scripts/rehearse-windows-services.ps1` runs the real service install from an elevated PowerShell: it extracts the package into a temporary ProgramData folder, installs with temporary service names (default `CanteraRehearsal` and `CanteraRehearsal.Worker`) and a temporary backup task, checks both services are running, the worker depends on the API, `/health/version` matches the manifest, provisioning works and the worker writes its audit digest, then stops and removes what it created (use `-Keep` to inspect). Pass a scratch database with a non-development password and the certificate password. `install.ps1` honours `-TlsPort` in the service health wait, checks `/health/ready`, and accepts `-BackupTaskName` for isolated rehearsals.

**Rehearsed 2026-12-15 (T-145 elevated):** the win-x64 1.2.0 package (schema `20261215120000_AdminApproval`) was installed from an elevated PowerShell with real Windows services `CanteraRehearsal` and `CanteraRehearsal.Worker` and the temporary backup task. The worker depended on the API, `/health/ready` answered 200, provisioning created tenant `rehearsal`, `/health/version` reported `1.2.0` and the migration, and the restarted worker service wrote the signed audit digest. Total **17.9 s**; the script stopped and removed the services, task and folder. The run also closed two install defects: the API and worker now implement the Windows Service lifetime (`Microsoft.Extensions.Hosting.WindowsServices`) and repeat `--ensure-runtime-role` calls work with a non-superuser owner because only the password changes for an existing role with the expected attributes.

The installers receive the runtime connection from `--ensure-runtime-role` through a restricted temporary file named by `CANTERA_RUNTIME_CONNECTION_FILE` and delete it immediately; the runtime password is not written to stdout or to a log. The connection string above is the owner and is only passed through the worker environment during install; request traffic never uses it. The owner credential is kept by the administrators for maintenance (`--migrate`, provisioning, backups) and host-level secret exposure is G9 in [`SECURITY.md`](SECURITY.md). Outside Development the API refuses to start with a known or placeholder signing key, or with the development database password (`Password=cantera`), so a package or Compose file cannot boot with the repository values (S-04).

**Compose (development and hosted profile).** `docker compose` requires `CANTERA_DB_PASSWORD`, `CANTERA_APP_PASSWORD` and `CANTERA_SIGNING_KEY`; copy [`.env.example`](../.env.example) to `.env` or run `scripts/docker-up.ps1`, which generates random values once and never commits them. The stack runs `db-role` (worker `--ensure-runtime-role`) and a one-shot `db-migrate` job (worker `--migrate`, the only service that receives the owner connection), then starts the app and worker with `cantera_app` and the generated signing key. `--seed` and `--demo` profiles wait for the migration job too. The development stack and the e2e suite connect the runtime the same way.

**Encryption keys.** File bytes (S-01), health text/numbers/notes (S-02) and candidate phone/address/emergency contact (G7) are encrypted with the key ring from `Secrets:Key` or `Auth:SigningKey` plus `Secrets:PreviousKeys`. Back that key up outside the host database/backup media: losing it makes stored files and protected rows unreadable. Rows written before each encryption change stay readable and are rewritten on the next write; rotating the key is described in [`SECURITY.md`](SECURITY.md) §3.4.

**Antivirus scan (G1, optional).** Uploads are scanned by ClamAV before any byte reaches the storage root when `Antivirus:Enabled=true`; set `Antivirus:Host` (mandatory in that mode), `Antivirus:Port` (default 3310) and `Antivirus:TimeoutSeconds` (default 10). The scanner speaks the clamd `zINSTREAM` protocol over TCP. An infected file (`FOUND`), an unreachable or timed-out daemon, or any answer that is not `OK` refuses the upload with `FILE_REJECTED` and writes nothing (fail-closed), so monitor clamd availability before enabling it. It is off by default; enable it for hosted deployments or clients whose security policy requires antivirus.

The Linux API unit grants `CAP_NET_BIND_SERVICE` (the only capability it needs) because the service account is unprivileged and the product answers on 443. The rehearsal ran on a clean Ubuntu 22.04 sandbox as root, with PostgreSQL reachable and the package extracted: the installer took **5.1 s** from the extracted package to both units active on an empty database, applying the 49 migrations on the way. The worker unit stayed `activating` while the API was stopped and became `active` ten seconds after the API was started, the backup timer appeared in `systemctl list-timers`, and provisioning the tenant with the packaged worker left `/health/version` answering the manifest version. That is the elevated install T-139 asked for; the 60-minute target still includes the PostgreSQL install and the certificate issuance, which the rehearsal took as given.

Then provision the tenant with the packaged worker (step 6), sign in and activate the licence from Administración. The ten steps fit the 60-minute target excluding the PostgreSQL install and the certificate issuance.

```
worker\Cantera.Worker.exe --provision --slug acme --email admin@acme.test --password "Cantera.2026!" `
    --name Administrador --legal-name "Acme, S.A. de C.V." --host acme.cantera.example
```

`--host` is optional for an on-premise install and required for a hosted tenant whose custom host is not a subdomain of `Hosts:BaseDomain`. Provisioning runs after the service has applied the migrations and creates the tenant, its catalogues, its six roles, the first administrator, the `tenant_host` row and `tenants/<id>/` under the storage root.

## 3. Update

| # | Step | Why |
| :--- | :--- | :--- |
| 1 | Announce the window and the data-loss window of a rollback | The client must know what a rollback costs before approving it |
| 2 | Take a manual dump and copy it off the host | The nightly dump may be 20 hours old |
| 3 | Stop the service | No writes during migration |
| 4 | Replace the binary with the new version | The binary carries its schema version |
| 5 | Start the service | Migrations run in one transaction |
| 6 | Check `/health/ready` and sign in | The only proof the update worked |
| 7 | Record the version, the duration and any warning in the log | Calibration data |

**Schema ahead of the binary.** The service refuses to start with `SCHEMA_AHEAD`. The only recovery is restoring the pre-update dump and the previous binary. Never run a downgrade migration.

### 3.1 Rollback

A rollback is a data-loss operation: everything written after the chosen dump is gone. The window is stated before the update, not after; the dump's name carries the instant it was taken.

1. Stop the service: `Stop-Service Cantera` (Windows) or `systemctl stop cantera` (Linux).
2. Restore the pre-update dump: `pg_restore --clean --if-exists --no-owner --no-privileges --dbname=cantera <dump>`.
3. Replace the binary folder with the previous package, keeping the failed one: move `<install>` to `<install>.failed-<stamp>` and copy the previous package into `<install>`.
4. Start the service and verify `/health/version` reports the previous manifest's version and `/health/ready` answers 200.
5. Restore the storage directory from the backup taken beside the dump.
6. Record the duration, the version and the data-loss window in the operations log.

`scripts/rollback.ps1` performs steps 1 to 4 and, when given `-StorageBackup`, step 5:

```
./scripts/rollback.ps1 -PreviousPath artifacts/win-x64 -TargetPath C:\Cantera -ServiceName Cantera
```

It reads `manifest.json` from the previous package, refuses to run without it, prints the data-loss window computed from the dump name, and waits up to 120 seconds for the version and readiness. On a development machine it restores through the PostgreSQL container when `pg_restore` is not on the PATH.

**Rehearsed 2026-12-05** against the 0.5.1 win-x64 package and a scratch database: restore 2.3 s, binary swap 1.3 s, start 0.9 s, health 2.7 s, total **7.3 s**. The version reported after the rollback was the package's, the schema went back one migration, and the `license` table the update had added was gone.

**Rehearsed 2026-12-14** against the 1.1.0 win-x64 package and a fresh database: 1.1.0 installed and provisioned (schema `20261205085655_OidcRedirectUri`), backup took 0.7 s, the update installed 1.2.0 and applied `20261214003934_SearchTrigrams`, and the rollback restored the dump, swapped the folder and answered `/health/version` with 1.1.0 and `/health/ready` 200. Restore 2.1 s, swap 0.6 s, start 0.1 s, health 5.4 s, total **8.3 s**. The rehearsal found and fixed a stderr handling bug in `rollback.ps1` (the `NOTICE` lines of the schema reset aborted the script under `ErrorActionPreference = Stop`). It ran with `-NoServices` and without elevation, so the database role ACL needed a reset on the rehearsal folder; the elevated Windows service registration is still the open half of T-145.

### 2.4 Timed rehearsal, 0.5.1

A fresh Windows folder and a new database, the win-x64 package:

| Stage | Measured |
| :--- | :--- |
| Clean install: installer writes config and folders, starts the API, waits for health | 7.0 s |
| Tenant and first administrator provisioning | 4.1 s |
| Licence activation from a local file, no network | under 1 s |
| Update: one pending migration applied on start | 4.3 s |
| Rollback: schema reset, dump restore, binary swap, start and health | 7.3 s |

The installer ran with `-NoServices` because the rehearsal shell was not elevated; it writes the same configuration and follows the same health path, and the service registration was validated with `-ValidateOnly`. PostgreSQL and the certificate are prerequisites outside the 60-minute target. Everything after them is under 30 seconds of hands-on work.

**Rehearsed 2026-12-15 (1.2.0 package, non-elevated):** the win-x64 package was published with schema `20261215100000_CandidatePiiEncryption` and installed into a fresh folder against a clean PostgreSQL 18 container with `install.ps1 -NoServices -SkipBackupTask -TlsPort 7443`. `/health/version` answered version `1.2.0` and migration `20261215100000_CandidatePiiEncryption`, the packaged worker provisioned tenant `acme`, and the worker loop wrote the signed audit digest for the previous UTC day under `data/storage/.audit-digests/<tenantId>/`. The elevated Windows service registration remains the open half of T-145; the publish tree contained no development or production settings.

### 2.5 Hosted mode

Set `Hosts:BaseDomain` (`cantera.example`) and the host decides the tenant: `acme.cantera.example` resolves the tenant with slug `acme`, and a row in `tenant_host` resolves a custom hostname. On every authenticated request the resolved tenant is compared with the token's tenant; a session from another tenant is refused. Without a base domain the on-premise `Tenant:Slug` answers, so an existing install needs no change. An unknown host answers `TENANT_NOT_FOUND` (404), and `/health/version` reports the slug the host resolved to. Provisioning writes the `tenant_host` row, the catalogues, the administrator and the `tenants/<id>/` storage prefix; uploads from that tenant land under it. The isolation is exercised with two tenants on one deployment, the same email in both and alternating requests on the same client and connection pool.

When a reverse proxy terminates TLS or rewrites the host, it must send `X-Forwarded-For`, `X-Forwarded-Proto` and `X-Forwarded-Host`. The API trusts them only from the addresses in `ForwardedHeaders:KnownProxies`; loopback is trusted by default, so a proxy on the same host needs no configuration, and a container gateway or remote proxy must be listed. A direct client cannot spoof the tenant host with a header, and the proxy must set, not append, the client address so a caller cannot choose its own rate-limit bucket. `AllowedHosts` still has to admit the host that reaches Kestrel, which standard proxies preserve.

**Reverse proxy and WAF (G8).** Hosted mode is exposed to the Internet and the product does not include a WAF or bot protection; the provider must put a reverse proxy with WAF in front and never publish Kestrel directly. Terminate TLS at the proxy or keep Kestrel TLS behind it, forward only to the app's port on the private network, and preserve `Host`. Set `ForwardedHeaders:KnownProxies` to the proxy addresses and configure the proxy to overwrite (not append) `X-Forwarded-For`, `X-Forwarded-Proto` and `X-Forwarded-Host`, so a caller cannot choose its own address or host; keep `AllowedHosts` limited to the public tenant hostnames. Put the WAF in blocking mode for the OWASP core rules, request-body limits (the app also caps multipart at 20 MB), method allowlists on `/api/v1/*`, bot/credential-stuffing throttling on `/api/v1/auth/*` and `/api/v1/portal/auth`, and per-IP rate limits at the proxy as an outer layer (the app's own limits stay active as defence in depth). Do not cache authenticated responses or cookies; strip client-supplied `X-Forwarded-*` headers before setting your own; allow the health probes without WAF authentication and alert on blocked-request spikes. Do not log full query strings at the proxy: the OIDC ticket and the portal access id now travel in the URL fragment (S-14), so they never reach the server, while old `?acceso=` links remain accepted and should not appear in new mailings. The single-tenant on-premise install still has no public surface and does not need it. A starting Nginx configuration with outer rate limits, overwritten forwarding headers, a method allowlist, query-free access logs and the ModSecurity/OWASP CRS hook is in [`deploy/nginx/cantera.conf.example`](../deploy/nginx/cantera.conf.example); the provider still supplies the blocking WAF/bot layer.

### 2.6 Export and delete a tenant

```
worker\Cantera.Worker.exe --export-tenant acme --output acme.zip
$env:ConnectionStrings__Owner = 'Host=localhost;Port=5432;Database=cantera;Username=owner;Password=<owner-password>'
worker\Cantera.Worker.exe --delete-tenant acme --confirm acme
```

The export writes the same zip the administrator downloads: the three CSVs, the stored files and the manifest. The deletion requires the slug as its confirmation, removes the rows in reverse dependency order computed from the catalogue, the host row, the audit and health log rows and the storage prefix, and appends a line to `platform.log` beside the worker. It runs with the owner connection (`ConnectionStrings__Owner`); the append-only triggers allow DELETE only to the table owner, never to `cantera_app` (S-10). It refuses the on-premise tenant this installation serves. Host resolution is not cached, so the deleted host answers 404 on the next request; the other tenant keeps its rows and files.

### 2.7 Directory sign-in

The administrator sets the issuer, the client id and the secret in Configuración (the secret is write-only). The login screen asks `/auth/oidc/status`, and when it is enabled offers the directory: `/auth/oidc/start` redirects with state, nonce and PKCE, the provider returns to `/auth/oidc/callback`, and the callback leaves a one-time ticket in the URL fragment that `/auth/oidc/exchange` turns into a session (the ticket never reaches the server or proxy request logs). The account is linked by the directory subject; a verified email links an existing account the first time. An unknown email is not provisioned. If the linked account has TOTP, the exchange returns an MFA challenge instead of a session and the login screen asks for the code (the same `/auth/mfa/verify` a password sign-in uses); an account without a factor enters directly. State and ticket are single-use and expire; a provider that cannot be reached answers `OIDC_PROVIDER_ERROR`.

**Directory egress (S-09).** The issuer must be an `https` URL that resolves to a public address. An on-premise identity provider on a private network has to be listed explicitly in `Auth:Oidc:AllowedPrivateHosts` (comma or semicolon separated host names); metadata, loopback, link-local and private addresses are otherwise refused before any request is made, redirects are not followed, responses are capped at 1 MB and the discovery document's `issuer` has to equal the configured value. `Auth:Oidc:AllowInsecureLoopback=true` permits plain `http` only to a loopback directory and is for development/e2e, not Production. The browser suite uses it with the local Keycloak profile.

**Rate limits and pool (S-11).** Expensive authenticated families have per-user windows under `RateLimit:*:PermitLimit` (search 120/min, reports 60/min, exports 30/min, uploads 30/min, shared `RateLimit:WindowSeconds`), in addition to the anonymous `Auth:RateLimit` and `Portal:RateLimit` IP windows; the load harness raises them in `scripts/perf/api.sh`. The runtime pool is capped by `Database:MaxPoolSize` (default 40) so it stays below PostgreSQL `max_connections` (100) with room for the worker, backups and maintenance; saturation or a transient database failure answers `503 DATABASE_UNAVAILABLE` with `Retry-After: 5`. Multipart requests are capped at 20 MB before parsing.

The client bundle is measured at 639 kB raw and 168 kB gzip after `npm run build`; the budget is 700 kB raw and 190 kB gzip, because the SPA ships in one chunk and a new dependency has to justify the growth. The browser suite exercises the whole flow against a real provider, not a stub. The `oidc` compose profile raises Keycloak with the `cantera` realm, the public client `cantera-e2e` (PKCE, callback `http://localhost:4173/api/v1/auth/oidc/callback`) and the user `directorio@acme.test`; `deploy/keycloak/` carries the realm in the image because a bind mount from the host is not available in every Docker Desktop setup. `scripts/e2e.ps1` starts it, waits for discovery, runs the spec and stops it; the spec creates the local account, configures the tenant, signs in on Keycloak's own form and clears the directory in a `finally`. To run it by hand:

```
docker compose --profile oidc up -d --build keycloak
./scripts/e2e.ps1            # 56 browser cases, including the real issuer
docker compose --profile oidc down
```

The realm is disposable: it lives inside the container, and a recreated container imports it again with the same user id. The callback URL is the origin the browser is on (the SPA sends it and only the same host is accepted) or `Auth:Oidc:RedirectBase` when a proxy hides the public address; the start stores it, so the exchange uses exactly the same value.

### 2.8 Audit digest (G4)

The worker writes one signed digest per tenant and closed UTC day under `<Storage:Root>/.audit-digests/<tenantId>/<yyyy-MM-dd>.json`. The first pass after 00:00 UTC closes the previous day; if the worker was down, it writes every missing closed day in order up to yesterday and never rewrites an existing file. The directory lives inside the storage root, so it travels with the storage backup and is never part of a tenant export.

Each file carries `version`, `tenantId`, `date`, `from`, `to`, `entryCount`, `previousChainHash`, `chainHash` and `signature`. The chain hash is SHA-256 over `cantera-audit-digest-v1`, the tenant, day bounds, previous chain hash and each audit row in `(occurred_at, id)` order (id, tenant, actor, role, entity, entity id, action, before, after, reason, IP, correlation id and instant, each length-prefixed). The signature is lowercase hex HMAC-SHA-256 with key `SHA-256(UTF-8(Secrets:Key))` over the UTF-8 canonical payload:

```
version=1
tenantId=<GUID>
date=<yyyy-MM-dd>
from=<yyyy-MM-ddTHH:mm:ss.fffffffZ>
to=<yyyy-MM-ddTHH:mm:ss.fffffffZ>
entryCount=<n>
previousChainHash=<hex or "-">
chainHash=<hex>
```

Verify a digest by recomputing the HMAC with the key ring (`HmacAuditDigestSigner`; `Secrets:PreviousKeys` verifies digests signed before a rotation), checking that `previousChainHash` equals the earlier day's `chainHash` and listing the directory for missing dates. The worker itself verifies each digest's signature and its previous-day link before chaining another day; a failed check stops the audit job with an error in the worker log. Copy the digest directory off-host with the backup: an attacker who controls the database, the digest directory and the key ring can rebuild the chain.

## 4. Backup and restore

### 4.1 What is backed up

| Item | Method | Frequency |
| :--- | :--- | :--- |
| Database | `pg_dump -Fc` | Daily at the configured hour |
| Storage (CVs, contracts, documents; includes `.dataprotection` and `.audit-digests`) | File copy or bucket sync | Daily, after the dump |
| Configuration and licence | Copied with the release manifest | On change |

A dump without the storage directory restores a database whose files are missing. Both, or neither.

The dump itself is not encrypted by the product (G5): file bytes and the sensitive columns (health, CURP/NSS, candidate phone and address/emergency contact) travel encrypted, but names, emails, business data and any legacy plaintext PII are readable inside the `pg_dump`. Application-level dump encryption was evaluated and deliberately left to the encrypted backup destination: native `pg_restore` stays compatible and the client owns the medium. Keep the destination on an encrypted volume or encrypted object store and copy the key ring separately.

The daily run is scheduled by the host: a Task Scheduler entry on Windows or a systemd timer on Linux, both registered by the install script. The worker takes the job over when it gains its schedule loop and the advisory lock; until then the host is what guarantees the night.

### 4.2 Retention

30 daily copies, 12 monthly. The monthly copy is the one that survives a corruption discovered three weeks late.

### 4.3 Restore procedure

| # | Step | Verify |
| :--- | :--- | :--- |
| 1 | Stop the service | — |
| 2 | Create an empty database | `createdb` |
| 3 | `pg_restore -d <db> <dump>` | No error in the output |
| 4 | Restore the storage directory to the same path | File count matches the manifest |
| 5 | Start the service | `/health/ready` 200 |
| 6 | Sign in and open a known candidate and a known contract | The file downloads and the hash verifies |
| 7 | Record duration and row counts in the rehearsal log | The row below |

### 4.4 Rehearsal log

| Date | Version | Dump size | Storage size | Duration | Rows recovered | Notes |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| 2026-11-25 | 0.0.1 | 23 KB | 0 | 0.3 s | 1 tenant · 1 user · 5 roles · 1 user_role · 22 refresh tokens | Rehearsed with `scripts/restore.ps1` into a clean PostgreSQL 18 in a second container, not into the source database |
| 2026-12-05 | 1.1.0 + 1.2.0 schema | 237 KB | 0 | 4.0 s | 49 tables + migrations history · 4 candidates · 4 applications · 1 offer · 225 audit entries | Dump and `pg_restore` inside the demo PostgreSQL 18, into `cantera_restore`, then dropped; the demo storage directory is empty |

**An unrehearsed restore is not a backup.** The first real rehearsal happens before the first client, and quarterly afterwards (NFR-3.3).

## 5. Monitoring

The product has no monitoring server. It exposes three probes and writes structured logs; the client's monitoring or a scheduled curl does the rest.

| Signal | Threshold | Action |
| :--- | :--- | :--- |
| `/health/ready` | 503 for 2 consecutive minutes | Page the operator; check PostgreSQL |
| Disk free | Below 15% | Purge old dumps; the storage quota is separate |
| Failed sign-ins | More than 20 in 10 minutes from one IP | Check the lockout log; possible credential stuffing |
| Outbox failures | More than 10 `failed` in an hour | Check SMTP credentials and connectivity |
| Mailbox poll | No successful poll in 30 minutes | Check IMAP credentials and the network |
| Backup | No dump file for 26 hours | Run it manually and find out why |
| Certificate expiry | 30 days | Renew |
| Audit digest | No digest file for yesterday by 01:00 UTC | Check the worker log and the storage root; the next pass catches up missed days |
| Antivirus scan | Uploads refused with `FILE_REJECTED` because clamd is unreachable | Restore clamd; disable `Antivirus:Enabled` only with a documented exception |

Logs are JSON with `correlationId`, `tenant`, `path`, `status` and `elapsedMs`. A user report with a correlation ID becomes one query, not a session.

## 6. Incident playbooks

### 6.1 The service does not start

| Check | Likely cause |
| :--- | :--- |
| `SCHEMA_AHEAD` in the log | Binary older than the schema; restore or update the binary |
| Connection refused to PostgreSQL | Database down, wrong port, or `pg_hba` rejecting the host |
| Licence error | Expired or altered file; replace it |
| Storage path not writable | Service account permission |

### 6.2 Sign-in fails for everyone

1. Check `/health/ready`.
2. Check the licence expiry.
3. Check the clock on the host: a skewed clock invalidates tokens and licence dates.
4. Check the administrator account is active.

### 6.3 A candidate's data must be erased urgently

1. Use `POST /candidates/{id}/erase` with an administrator session.
2. Confirm the files are gone from storage and the record is anonymized.
3. Confirm the audit entry.
4. If the erasure is legally motivated, export the entry and hand it to the client; the product does not produce a legal certificate.

### 6.4 Suspected cross-tenant access in hosted mode

1. Query the audit by date and tenant.
2. Compare the session tenant against the accessed entity.
3. If a policy is missing, stop the affected tenant's host and apply the migration.
4. Run the isolation test against production data shape, not the fixture.

### 6.5 A contract file is reported as altered

1. Do not delete the record.
2. Download the file, compute the hash and compare with the stored one.
3. If it differs, preserve both, notify the client, and open an investigation: the file changed outside the application.

## 7. Capacity model

| Resource | Single tenant | Hosted, 200 tenants |
| :--- | :--- | :--- |
| vCPU | 4 | 8 |
| RAM | 8 GB | 32 GB |
| Database | 20 GB | 500 GB |
| Storage | 10 GB per tenant quota | 2 TB |
| Concurrent users | 50 | 20 per tenant, 400 peak |
| Backup window | 20 minutes for 20 GB | 2 hours incremental |

The application is stateless apart from the storage root; scaling is a bigger host, not more hosts (ADR-0006).

## 8. Scheduled jobs

| Job | Interval | Owner | Failure visibility |
| :--- | :--- | :--- | :--- |
| Mailbox poll | 2 minutes | Worker | No poll in 30 minutes is an alert |
| Outbox sender | 30 seconds | Worker | `failed` rows above 10 per hour |
| Offer expiry | Hourly | Worker | One notification per expired offer |
| Scheduled request send | Every worker pass | Worker | A request past its instant without sending is a log line |
| Retention sweep | Daily 03:00 | Worker | Report of processed records in the log |
| Audit digest | Daily after 00:00 UTC (catch-up for missed days) | Worker | Missing digest for yesterday |
| Backup | Daily, configured hour | Host scheduler | Missing file for 26 hours |

All jobs take a PostgreSQL advisory lock, so a second instance skips rather than duplicates.

## 9. Data export and exit

A client who leaves takes their data (SYS-08, NFR-5.4).

| Item | Format |
| :--- | :--- |
| Candidates, applications, requests, vacancies, contracts | CSV per entity, UTF-8, semicolon separated |
| Files | Zip with the same relative path used in storage |
| Manifest | `manifest.json` with row counts and file count, and the export timestamp |
| Schema | The migration name included in the manifest |

The export is produced within five business days of the request, and the deletion of the tenant after the export is confirmed in writing. There is no "export only some columns": a partial export is a support ticket that never closes.
