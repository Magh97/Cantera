#!/usr/bin/env bash
# NFR-1.3 and NFR-1.4 regression gate: seed the perf tenant, publish the API, run the two
# deterministic k6 profiles, and fail on the first threshold breach.
#
#   bash scripts/perf/gate.sh
#
# It is the script the scheduled GitHub Actions job runs; nothing here is specific to CI.
# PostgreSQL comes from scripts/perf/db.sh and the owner runs migrations and the seed. The API
# under measurement runs as `cantera_app`, the NOSUPERUSER NOBYPASSRLS role, so the tenant
# policy is part of the number.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
connection="${ConnectionStrings__Default:-Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera}"
api_url="${API_URL:-https://localhost:7080}"
log_dir="$root/perf/results"

command -v docker >/dev/null 2>&1 || {
  echo "docker is required." >&2
  exit 1
}
command -v dotnet >/dev/null 2>&1 || {
  echo "dotnet is required." >&2
  exit 1
}
command -v k6 >/dev/null 2>&1 || {
  echo "k6 is required; install it or run the grafana/k6 image." >&2
  exit 1
}
command -v curl >/dev/null 2>&1 || {
  echo "curl is required to wait for the API." >&2
  exit 1
}

mkdir -p "$log_dir"

echo 'Starting PostgreSQL...'
bash "$root/scripts/perf/db.sh"

echo 'Migrating the schema as the owner...'
(cd "$root" && dotnet tool restore)
(cd "$root" && ConnectionStrings__Default="$connection" \
  dotnet ef database update \
  --project src/Cantera.Infrastructure \
  --startup-project src/Cantera.Api)

echo 'Resetting and seeding the perf tenant as the owner...'
Auth__SigningKey="${Auth__SigningKey:-dev-only-signing-key-change-me-0123456789abcdef}" \
  bash "$root/scripts/perf/refresh.sh" --provision

echo 'Publishing the API the installation ships...'
bash "$root/scripts/perf/publish.sh"

echo 'Starting the API as cantera_app...'
Auth__SigningKey="${Auth__SigningKey:-dev-only-signing-key-change-me-0123456789abcdef}" \
  bash "$root/scripts/perf/api.sh" > "$log_dir/api.log" 2>&1 &
api_pid=$!
trap 'kill "$api_pid" 2>/dev/null || true; wait "$api_pid" 2>/dev/null || true' EXIT

ready=0
for _ in $(seq 1 120); do
  if curl -k -f -s -o /dev/null "$api_url/api/v1/health/ready"; then
    ready=1
    break
  fi
  sleep 1
done

if [[ "$ready" -ne 1 ]]; then
  echo 'The API did not answer readiness within 120 seconds.' >&2
  tail -n 40 "$log_dir/api.log" >&2 || true
  exit 1
fi

echo 'NFR-1.4: the nine reports over the 24-month range...'
k6 run \
  -e "API_URL=$api_url" -e API_HOST=perf.localhost -e ITERATIONS=20 \
  --summary-export="$log_dir/reports.json" \
  "$root/perf/k6/reports.js"

echo 'NFR-1.3: one 1,000-card pipeline at 10 VUs...'
k6 run \
  -e "API_URL=$api_url" -e API_HOST=perf.localhost -e DURATION=2m \
  --summary-export="$log_dir/pipeline.json" \
  "$root/perf/k6/pipeline.js"

echo 'Perf gate passed.'
