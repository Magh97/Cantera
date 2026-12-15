#!/usr/bin/env bash
# Runs the browser suite against a real API and a real database. The twin of e2e.ps1
# for Linux and CI.
#
# Prerequisites: PostgreSQL reachable at ConnectionStrings__Owner (the owner, for the reset,
# the catalogue repair and the migrations), and `npx playwright install chromium` in web/.
# The API itself runs as cantera_app, the NOSUPERUSER NOBYPASSRLS role from scripts/dev/app-role.sql.
#
# The suite owns its database. It resets the rows earlier runs left behind, seeds the
# catalogues the flows read, starts the API with the development licence and the MFA
# policy off, and raises the real OIDC issuer when Docker Compose is available. The
# real-issuer spec skips itself with a warning when the issuer does not answer.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OWNER_CONNECTION="${ConnectionStrings__Owner:-Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera}"
APP_CONNECTION="${ConnectionStrings__Default:-Host=localhost;Port=5432;Database=cantera;Username=cantera_app;Password=cantera}"
SLUG="${CANTERA_E2E_SLUG:-acme}"

# S-04: Compose requires the three secrets at interpolation time even when only the oidc/keycloak
# profile is raised. The browser suite never brings up the db/app services, so placeholders are
# enough to let the keycloak service start; a real deployment sets unique values.
export CANTERA_DB_PASSWORD="${CANTERA_DB_PASSWORD:-e2e-owner-not-used}"
export CANTERA_APP_PASSWORD="${CANTERA_APP_PASSWORD:-e2e-runtime-not-used}"
export CANTERA_SIGNING_KEY="${CANTERA_SIGNING_KEY:-e2e-signing-not-used-0123456789abcdef}"
EMAIL="${CANTERA_E2E_EMAIL:-admin@acme.test}"
PASSWORD="${CANTERA_E2E_PASSWORD:-Cantera.2026!}"
PROJECT="${CANTERA_E2E_PROJECT:-chromium}"

# Without the development certificate the API falls back to plain HTTP on 5080; the
# client proxy reads the same variable.
export CANTERA_API_URL="${CANTERA_API_URL:-http://localhost:5080}"
export CANTERA_E2E_EMAIL="$EMAIL"
export CANTERA_E2E_PASSWORD="$PASSWORD"
export CANTERA_E2E_SLUG="$SLUG"

LICENSE_DIR="$(mktemp -d)"
LICENSE_PATH="$LICENSE_DIR/license.json"
API_PID=""
KEYCLOAK_STARTED=0

cleanup() {
    if [ -n "${API_PID:-}" ]; then
        kill "$API_PID" 2>/dev/null || true
    fi
    if [ "$KEYCLOAK_STARTED" -eq 1 ]; then
        docker compose -f "$ROOT/docker-compose.yml" --profile oidc stop keycloak >/dev/null 2>&1 || true
    fi
    rm -rf "$LICENSE_DIR"
}
trap cleanup EXIT

cd "$ROOT/web"
npm run build
cd "$ROOT"

# The suite owns this database; clearing its rows keeps a five-hundred-position chart
# drawable run after run. The CI job creates the container with this name.
if docker ps --format '{{.Names}}' 2>/dev/null | grep -qx 'cantera-postgres'; then
    docker exec -i cantera-postgres psql -U cantera -d cantera -v ON_ERROR_STOP=1 \
        < "$ROOT/scripts/reset-dev-data.sql"
fi

ConnectionStrings__Default="$OWNER_CONNECTION" \
    dotnet run --project "$ROOT/src/Cantera.Worker" --no-build -- \
    --seed-catalogues --slug "$SLUG"

# The suite also exercises the tenant policy: the API runs as cantera_app, not as the owner.
if docker ps --format '{{.Names}}' 2>/dev/null | grep -qx 'cantera-postgres'; then
    docker exec -i cantera-postgres psql -U cantera -d cantera -v ON_ERROR_STOP=1 \
        < "$ROOT/scripts/dev/app-role.sql"
fi

# T-138: a real issuer for the directory spec, when Docker Compose is available. The
# spec skips itself if the issuer never answers; a missing Docker is a warning, not a
# failure of the rest of the suite.
if docker compose version >/dev/null 2>&1; then
    if docker compose -f "$ROOT/docker-compose.yml" --profile oidc up -d keycloak >/dev/null 2>&1; then
        KEYCLOAK_STARTED=1
        ISSUER="http://localhost:8082/realms/cantera"
        DIRECTORY_READY=0
        for _ in $(seq 1 90); do
            if curl -fsS "$ISSUER/.well-known/openid-configuration" >/dev/null 2>&1; then
                DIRECTORY_READY=1
                break
            fi
            sleep 2
        done

        if [ "$DIRECTORY_READY" -eq 1 ]; then
            export CANTERA_E2E_KEYCLOAK=1
            export CANTERA_E2E_KEYCLOAK_ISSUER="$ISSUER"
        else
            echo "The real issuer did not answer; the directory spec will skip." >&2
        fi
    else
        echo "Keycloak could not start; the directory spec will skip." >&2
    fi
else
    echo "Docker Compose is not available; the directory spec will skip." >&2
fi

# S-03: the migrations were applied by --seed-catalogues (owner). The API service runs as
# cantera_app and its environment carries no owner credential.
unset ConnectionStrings__Owner
export ConnectionStrings__Default="$APP_CONNECTION"
export Database__MigrateOnStart=false
export Tenant__Slug="$SLUG"
export License__Path="$LICENSE_PATH"
export License__PublicKey="$(cat "$ROOT/scripts/license/dev-public.txt")"
# IAM-09 is enforced in production; the suite runs with it off so the older specs keep
# signing in with a password. mfa.spec.ts covers the flows of an account with a factor.
export Auth__MfaRequiredForAdministrators=false
# The browser suite signs in from one address hundreds of times in a minute; the production
# default stays at 120/min and the suite raises it so a test is not a rate-limit test.
export Auth__RateLimit__PermitLimit=2000
# S-11. The browser suite is not a rate-limit test either: raise the per-user search, report,
# export and upload ceilings the same way the login ceiling is raised.
export RateLimit__Search__PermitLimit=2000
export RateLimit__Reports__PermitLimit=2000
export RateLimit__Exports__PermitLimit=2000
export RateLimit__Uploads__PermitLimit=2000
# S-09. The browser suite runs a local Keycloak over http://localhost:8082; production keeps the
# loopback escape hatch off and requires https for every directory URL.
export Auth__Oidc__AllowInsecureLoopback=true
# The callback returns to the preview the browser is on, not to the API port the proxy
# targets; the start and the exchange use the same stored value.
export Auth__Oidc__RedirectBase="http://localhost:4173"

dotnet run --project "$ROOT/src/Cantera.Api" --no-build &
API_PID=$!

READY=0
for _ in $(seq 1 60); do
    if curl -kfsS "$CANTERA_API_URL/api/v1/health/ready" >/dev/null 2>&1; then
        READY=1
        break
    fi
    sleep 1
done

if [ "$READY" -ne 1 ]; then
    echo "The API did not answer readiness at $CANTERA_API_URL" >&2
    exit 1
fi

cd "$ROOT/web"
npx playwright test --project="$PROJECT"
