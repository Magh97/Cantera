#!/usr/bin/env bash
# Runs the published perf API on the WSL/Linux host under measurement.
#
#   bash scripts/perf/publish.sh        # once, or after a code change
#   bash scripts/perf/api.sh            # foreground; Ctrl+C to stop
#
# It listens on 0.0.0.0:7080 with TLS, as `cantera_app`, with the request log off. k6 runs on
# Windows (outside the 4/8 WSL budget) and sends Host: perf.localhost.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
publish="$root/artifacts/perf"
binary="$publish/Cantera.Api"

if [[ ! -x "$binary" ]]; then
  echo "The published binary is missing. Run: bash scripts/perf/publish.sh" >&2
  exit 1
fi

mkdir -p "$root/certs"
certificate="$root/certs/cantera.local.pfx"
if [[ ! -f "$certificate" ]]; then
  echo "Creating the development TLS certificate..."
  dotnet dev-certs https -ep "$certificate" -p cantera-dev
fi

license_dir="${HOME}/.cantera"
license_path="${License__Path:-$license_dir/perf-license.json}"
mkdir -p "$(dirname "$license_path")"

export ASPNETCORE_ENVIRONMENT="${ASPNETCORE_ENVIRONMENT:-Development}"
export ASPNETCORE_CONTENTROOT="$publish"
export ConnectionStrings__Default="${ConnectionStrings__Default:-Host=localhost;Port=5432;Database=cantera;Username=cantera_app;Password=cantera}"
export Database__MigrateOnStart='false'
export AllowedHosts='localhost;perf.localhost'
export Auth__RateLimit__PermitLimit='2000'
# S-11. The load profiles reuse a small pool of seeded users on purpose; the production per-user
# ceilings stay in place and the measurement harness raises them like the login ceiling.
export RateLimit__Search__PermitLimit='100000'
export RateLimit__Reports__PermitLimit='100000'
export RateLimit__Exports__PermitLimit='100000'
export RateLimit__Uploads__PermitLimit='100000'
export Auth__MfaRequiredForAdministrators='false'
export Tls__Port='7080'
export Tls__CertificatePath="$certificate"
export Tls__CertificatePassword='cantera-dev'
export License__Path="$license_path"

if [[ -f "$root/scripts/license/dev-public.txt" ]]; then
  export License__PublicKey="$(cat "$root/scripts/license/dev-public.txt")"
fi

echo "API: https://localhost:7080  (Host: perf.localhost)"
echo "Content root: $publish"

exec "$binary" \
  --Logging:LogLevel:Default=Warning \
  --Logging:LogLevel:Microsoft.AspNetCore=Warning \
  --Logging:LogLevel:Cantera=Warning
