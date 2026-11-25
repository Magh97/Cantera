#!/usr/bin/env bash
# Runs the browser suite against a real API and a real database. The twin of e2e.ps1
# for Linux and CI.
#
# Prerequisites: PostgreSQL reachable at ConnectionStrings__Default, and
# `npx playwright install chromium` in web/.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CONNECTION="${ConnectionStrings__Default:-Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera}"

# Without the development certificate the API falls back to plain HTTP on 5080; the
# client proxy reads the same variable.
export CANTERA_API_URL="${CANTERA_API_URL:-http://localhost:5080}"
export CANTERA_E2E_EMAIL="${CANTERA_E2E_EMAIL:-admin@acme.test}"
export CANTERA_E2E_PASSWORD="${CANTERA_E2E_PASSWORD:-Cantera.2026!}"

cd "$ROOT/web"
npm run build
cd "$ROOT"

ConnectionStrings__Default="$CONNECTION" dotnet run --project src/Cantera.Api --no-build &
API_PID=$!
trap 'kill $API_PID 2>/dev/null || true' EXIT

ready=0
for _ in $(seq 1 40); do
    if curl -fsS "$CANTERA_API_URL/api/v1/health/ready" >/dev/null 2>&1; then
        ready=1
        break
    fi
    sleep 1
done

if [ "$ready" -ne 1 ]; then
    echo "The API did not answer readiness at $CANTERA_API_URL" >&2
    exit 1
fi

cd "$ROOT/web"
npx playwright test --project=chromium

