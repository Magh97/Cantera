# Demo environment

A dedicated `demo` tenant, refreshed every day, so the product can be shown with a clean and
predictable dataset: a pending approval, an open vacancy with candidates across stages, two
interviews, a client and two placements. It never touches the `acme` tenant the end-to-end suite
uses.

## 1. What is where

| Piece | Role |
| :--- | :--- |
| `tenant demo` | The demo tenant. Its own host and administrator. |
| `scripts/demo/seed.sql` | Resets only the demo tenant's transactional rows and rebuilds the curated dataset with dates relative to today. |
| `scripts/demo/role.sql` | Creates the runtime role `cantera_app`: `NOSUPERUSER NOBYPASSRLS`, with table and sequence grants. |
| `scripts/demo/refresh.ps1` | Local: provisions if asked, then runs `role.sql` + `seed.sql`. |
| `docker-compose.yml` | `demo-provision` (one shot) and `demo-seed` (daily loop), both behind the `demo` profile. The `db` service creates `cantera_app` on every start (`db-init`), and the app and worker connect as it. |

## 2. One-time setup

Provision the tenant and seed it:

```powershell
# Local development database (container cantera-postgres)
.\scripts\demo\refresh.ps1 -Provision
```

or with Docker Compose:

```bash
docker compose --profile demo up demo-provision   # creates the tenant
docker compose --profile demo up -d demo-seed     # starts the daily loop (first refresh now)
```

The seed adds two host rows: `demo.localhost` and `127.0.0.1`. Use the first with a DNS/hosts
entry, or the loopback one for a local demo:

```text
127.0.0.1  demo.localhost
```

## 3. The application must use the non-superuser role

The demo showed the `acme` placements before this was fixed: the development database user
`cantera` is a superuser, and PostgreSQL lets superusers bypass row-level security. The runtime
role is `cantera_app`, created by `role.sql`, and the tenant policy then filters every query.

Run the demo API with:

```text
ConnectionStrings__Default=Host=db;Port=5432;Database=cantera;Username=cantera_app;Password=cantera
Database__MigrateOnStart=false
AllowedHosts=localhost;cantera.local;demo.localhost;127.0.0.1
```

- `MigrateOnStart=false`: the app role does not own the schema; migrations run with the owner
  during setup.
- `AllowedHosts` must include the demo host or Kestrel answers `400 Invalid Hostname`.
- The seed and the tenant provisioning keep using the owner (`cantera`), because they create and
  reset data across the tenant.

The web development server already allows `demo.localhost` and `127.0.0.1` in
`web/vite.config.ts`; open **http://demo.localhost:5173** (or `http://127.0.0.1:5173`).

## 4. The daily refresh

The compose service runs `role.sql` and `seed.sql` on start and every 24 hours:

```bash
docker compose --profile demo up -d demo-seed
docker compose logs -f demo-seed
```

On a host without Docker, schedule the same two psql files. Windows Task Scheduler:

```powershell
schtasks /Create /TN "Cantera demo refresh" /SC DAILY /ST 03:00 ^
  /TR "powershell -ExecutionPolicy Bypass -File D:\Projects\cantera\scripts\demo\refresh.ps1"
```

Linux cron:

```cron
0 3 * * * psql -v ON_ERROR_STOP=1 -f /opt/cantera/scripts/demo/role.sql && psql -v ON_ERROR_STOP=1 -f /opt/cantera/scripts/demo/seed.sql
```

Schedule it at night: the tenant is briefly empty between the reset and the end of the seed.

## 5. The dataset

Every run rebuilds:

- **One pending request**: Gerente Comercial, requested by Laura Méndez, waiting on the fixed
  approver at level 2. It appears in **Esperan mi decisión**.
- **One open vacancy**: Analista de Datos, with two openings.
- **Six candidates** across the board: two finalists, one interview, one screening, two received.
- **Two interviews**: one scheduled, one completed and passed.
- **One client**: Norte Sur, with an 18% fee profile, two accepted submissions and two placements:
  one pending ($8,640) and one paid ($6,480).
- **One published health questionnaire**: two submitted records, one draft, one open procedure and
  one attended procedure with their consultation log.
- **Two portal links**: Lucía Mena and Diego Castro. The first access enrolls the CURP; their
  personal record starts empty and can be filled from the portal.
- Dates are relative to today, so the board never shows a vacancy opened months ago.

The development dataset in `scripts/dev/flows.sql` mirrors that commercial slice for `acme`
(Norte Sur, its submissions and two placements) and adds a published health questionnaire with
submitted answers, open and attended procedures; `scripts/dev/flows.ps1` links candidate 9's
portal access and saves the personal record through the API, so the portal and health screens are
demo-ready without handcrafting rows.

The demo portal links are stable across refreshes:

| Candidate | Access | CURP for the first access | Birth date |
| :--- | :--- | :--- | :--- |
| Lucía Mena | `http://demo.localhost:5173/portal?acceso=d2000000-0000-4000-8000-000000000001` | `MEML900515MDFNNN09` | 1990-05-15 |
| Diego Castro | `http://demo.localhost:5173/portal?acceso=d2000000-0000-4000-8000-000000000002` | `CADI920810HDFSTR07` | 1992-08-10 |

Use the same host the demo is opened on (`demo.localhost:5173` or `127.0.0.1:5173`). The seed does
not store encrypted profile data; the first access enrols the CURP and the candidate saves the
record, which is the portal flow itself.

The seed does not touch users, roles, settings or catalogues beyond the demo tenant's own
transactional rows and the demo requester.

## 6. Verify

```sql
select count(*) from placement where tenant_id = (select id from tenant where slug = 'demo');
-- 2

select count(*) from candidate where tenant_id = (select id from tenant where slug = 'demo');
-- 6

select count(*) from health_answer where tenant_id = (select id from tenant where slug = 'demo');
-- 14

select count(*) from health_procedure where tenant_id = (select id from tenant where slug = 'demo');
-- 2

select count(*) from candidate_portal_identity where tenant_id = (select id from tenant where slug = 'demo');
-- 2
```

Then sign in at `http://demo.localhost:5173` with **demo@cantera.test / Cantera.2026!** and check:

- Solicitudes → Esperan mi decisión: the Gerente Comercial request.
- Vacantes → Analista de Datos → Embudo: 6 active applications.
- Colocaciones: 2 placements, one client, $8,640 pending and $6,480 paid.
- Salud → Tablero: 3 candidates (2 submitted, 1 draft), 1 open and 1 attended procedure.
- Open a portal link, enter the CURP and birth date from the table above, and check the submitted
  health answers; the personal record starts empty and can be saved.

## 7. Safety rules

- The seed is **only** for the `demo` slug; it refuses to run if the tenant is missing.
- The demo tenant must never hold real candidates or customer data.
- `cantera_app` must stay `NOSUPERUSER NOBYPASSRLS`; a superuser runtime silently disables the
  tenant isolation.
- The refresh job uses the owner role to reset and seed; do not expose that connection to the
  application.

## 8. Shared development database

The seed only resets the demo tenant, but two things are shared when the e2e suite and the demo
use the same `cantera` database:

- `scripts/reset-dev-data.sql` is tenant-agnostic: a test run deletes the demo rows too. Run
  `.\scripts\demo\refresh.ps1` after the suite, or point the e2e at another database.
- The e2e API runs with the owner role, which bypasses RLS. A demo API on that same role would see
  the demo rows mixed with `acme`; always run the demo API with `cantera_app`.

For a hosted demo, the clean setup is a separate database or instance for `demo`.
