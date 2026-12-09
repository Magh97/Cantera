#!/usr/bin/env bash
# Linux/WSL twin of refresh.ps1: role, reset, seed and fixture export for the perf tenant.
#
#   bash scripts/perf/refresh.sh
#   bash scripts/perf/refresh.sh --provision
#
# It talks to the PostgreSQL container with `docker exec` (Docker Engine inside WSL, or a
# reachable daemon). The API that measures must run as `cantera_app`, not as the owner.
set -euo pipefail

slug="perf"
tenant_host="perf.localhost"
email="perf@cantera.test"
password="Cantera.2026!"
container="cantera-postgres"
connection="Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera"
provision=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    --provision) provision=1; shift ;;
    --slug) slug="$2"; shift 2 ;;
    --host) tenant_host="$2"; shift 2 ;;
    --email) email="$2"; shift 2 ;;
    --password) password="$2"; shift 2 ;;
    --container) container="$2"; shift 2 ;;
    --connection) connection="$2"; shift 2 ;;
    -h|--help)
      sed -n '2,9p' "$0"
      exit 0
      ;;
    *)
      echo "Unknown argument: $1" >&2
      exit 2
      ;;
  esac
done

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
scripts="$root/scripts/perf"
data="$root/perf/data"

command -v docker >/dev/null 2>&1 || {
  echo "docker is required; install Docker Engine inside WSL or expose the daemon." >&2
  exit 1
}

if ! docker inspect -f '{{.State.Running}}' "$container" 2>/dev/null | grep -q true; then
  echo "The container '$container' is not running. Start PostgreSQL first (docker compose up -d db)." >&2
  exit 1
fi

mkdir -p "$data"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

run_sql_file() {
  docker exec -i "$container" psql -U cantera -d cantera -v ON_ERROR_STOP=1 < "$1"
}

run_sql_text() {
  docker exec -i "$container" psql -U cantera -d cantera -v ON_ERROR_STOP=1 -t -A -f - < "$1"
}

if [[ "$provision" -eq 1 ]]; then
  echo "Provisioning tenant '$slug'..."
  if ! ConnectionStrings__Default="$connection" dotnet run --project "$root/src/Cantera.Worker" \
    -c Release -- \
    --provision --slug "$slug" --email "$email" --password "$password" --host "$tenant_host" \
    --name 'Administrador' --legal-name 'Cantera Perf'; then
    echo "Provision did not complete (the tenant may already exist). Continuing to seed."
  fi
fi

echo "Creating the application role (idempotent)..."
run_sql_file "$scripts/role.sql"

echo "Resetting and seeding tenant '$slug'..."
run_sql_file "$scripts/seed.sql"

echo "Exporting the fixtures..."

cat > "$tmp/ids.sql" <<SQL
select json_build_object(
  'tenantId', t.id,
  'tenantSlug', t.slug,
  'apiHost', '${tenant_host}',
  'login', json_build_object('email', '${email}', 'password', '${password}'),
  'stages', (select json_object_agg(key, id) from pipeline_stage where tenant_id = t.id),
  'channels', (select json_object_agg(key, id) from publication_channel where tenant_id = t.id),
  'documentTypeId', (
    select id from document_type where tenant_id = t.id and key = 'identification' limit 1),
  'request', json_build_object(
    'id', (select id from headcount_request where tenant_id = t.id order by created_at limit 1),
    'unitId', (select id from org_unit where tenant_id = t.id and code = 'U01'),
    'positionId', (select id from position where tenant_id = t.id and code = 'P0001'),
    'templateId', (select id from job_template where tenant_id = t.id and name = 'Perfil 1')),
  'vacancies', json_build_object(
    'pipeline', '60000000-0000-4000-8000-000000000001'::uuid,
    'write', '60000000-0000-4000-8000-000000000002'::uuid,
    'all', (select json_agg(id order by id) from vacancy where tenant_id = t.id)),
  'clients', (select json_agg(id order by code) from organization where tenant_id = t.id and kind = 'client'),
  'users', (
    select json_agg(json_build_object('id', id, 'email', email) order by email)
    from user_account where tenant_id = t.id and email like 'perf%@perf.test'),
  'candidateIds', (
    select json_agg(id order by email)
    from (select id, email from candidate where tenant_id = t.id order by email limit 5000) c)
)
from tenant t
where t.slug = '${slug}';
SQL

run_sql_text "$tmp/ids.sql" > "$data/ids.json"

if [[ ! -s "$data/ids.json" ]]; then
  echo "The fixture export returned nothing." >&2
  exit 1
fi

cat > "$tmp/write.sql" <<SQL
select a.id
from application a
join vacancy v on v.id = a.vacancy_id
join pipeline_stage s on s.id = a.current_stage_id
where a.tenant_id = (select id from tenant where slug = '${slug}')
  and v.id = '60000000-0000-4000-8000-000000000002'::uuid
  and s.key = 'received'
order by a.id;
SQL

run_sql_text "$tmp/write.sql" > "$data/write-apps.txt"

if [[ ! -s "$data/write-apps.txt" ]]; then
  echo "The write application pool is empty." >&2
  exit 1
fi

{
  cat <<'PDF'
%PDF-1.4
1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj
3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R >> endobj
4 0 obj << /Length 44 >>
stream
BT /F1 18 Tf 72 760 Td (Cantera perf fixture) Tj ET
endstream
endobj
trailer << /Root 1 0 R >>
%%EOF
PDF
} > "$data/sample.pdf"

# The API checks the %PDF prefix and the size, not the internal xref table.
truncate -s 20000 "$data/sample.pdf"

applications="$(wc -l < "$data/write-apps.txt" | tr -d ' ')"
echo "Perf '$slug' refreshed."
echo "  Host: $tenant_host"
echo "  Login: $email / $password (plus perf1..perf50@perf.test)"
echo "  Fixtures: $data ($applications writable applications)"
