#!/usr/bin/env bash
# Installs the packaged API and worker as systemd units, with their configuration and folders.
#
# SYS-06. Run as root from the extracted package:
#     sudo ./scripts/install.sh /opt/cantera "Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera"
#
# Environment overrides:
#     CANTERA_CERTIFICATE, CANTERA_CERTIFICATE_PASSWORD, CANTERA_TENANT_SLUG,
#     CANTERA_STORAGE, CANTERA_SIGNING_KEY, CANTERA_RUNTIME_PASSWORD,
#     CANTERA_INSTALL_CHECK=1 (validate only)
set -euo pipefail

INSTALL_PATH="${1:-/opt/cantera}"
CONNECTION="${2:-Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera}"
CHECK_ONLY="${CANTERA_INSTALL_CHECK:-0}"

SERVICE_NAME="cantera"
WORKER_NAME="cantera-worker"
SERVICE_USER="cantera"
TENANT_SLUG="${CANTERA_TENANT_SLUG:-acme}"
TLS_PORT="${CANTERA_TLS_PORT:-443}"
RUNTIME_PASSWORD="${CANTERA_RUNTIME_PASSWORD:-}"
API="$INSTALL_PATH/Cantera.Api"
WORKER="$INSTALL_PATH/worker/Cantera.Worker"
MANIFEST="$INSTALL_PATH/manifest.json"
CERT="${CANTERA_CERTIFICATE:-$INSTALL_PATH/certs/cantera.local.pfx}"
CERT_PASSWORD="${CANTERA_CERTIFICATE_PASSWORD:-}"
STORAGE="${CANTERA_STORAGE:-$INSTALL_PATH/data/storage}"
LICENSE="$INSTALL_PATH/license/license.json"
BACKUPS="$INSTALL_PATH/data/backups"

for required in "$API" "$WORKER" "$MANIFEST" "$CERT"; do
    if [[ ! -e "$required" ]]; then
        echo "Missing $required. Extract the full package and place the certificate before installing." >&2
        exit 1
    fi
done

VERSION="$(grep -m1 '"version"' "$MANIFEST" | sed 's/.*"version"[^"]*"\([^"]*\)".*/\1/')"
SCHEMA="$(grep -m1 '"schema"' "$MANIFEST" | sed 's/.*"schema"[^"]*"\([^"]*\)".*/\1/')"

echo "Package: version ${VERSION:-unknown}, schema ${SCHEMA:-unknown}."

if [[ "$CHECK_ONLY" == "1" ]]; then
    echo "Validation only. The install would:"
    echo "  create or refresh the runtime role cantera_app (NOSUPERUSER NOBYPASSRLS)"
    echo "  apply the pending migrations with the owner connection"
    echo "  write  $INSTALL_PATH/appsettings.Production.json (runtime connection only)"
    echo "  create $STORAGE, $BACKUPS and $(dirname "$LICENSE")"
    echo "  register $SERVICE_NAME and $WORKER_NAME for tenant $TENANT_SLUG"
    echo "  start the API and wait for https://localhost/api/v1/health/ready"
    exit 0
fi

if [[ "$EUID" -ne 0 ]]; then
    echo "Run as root: sudo $0 $INSTALL_PATH" >&2
    exit 1
fi

if [[ "$CONNECTION" =~ [Pp](assword|wd)=cantera(;|$) ]]; then
    echo "The connection string uses the development database password. Set a unique password for the owner before installing." >&2
    exit 1
fi

if ! id "$SERVICE_USER" >/dev/null 2>&1; then
    useradd --system --home "$INSTALL_PATH" --shell /usr/sbin/nologin "$SERVICE_USER"
    echo "Created the service account $SERVICE_USER."
fi

mkdir -p "$STORAGE" "$BACKUPS" "$(dirname "$LICENSE")" "$INSTALL_PATH/certs"

if [[ -z "${CANTERA_SIGNING_KEY:-}" ]] && [[ -f "$INSTALL_PATH/appsettings.Production.json" ]]; then
    CANTERA_SIGNING_KEY="$(grep -m1 '"SigningKey"' "$INSTALL_PATH/appsettings.Production.json" | sed 's/.*"SigningKey"[^"]*"\([^"]*\)".*/\1/')"
fi

if [[ -z "${CANTERA_SIGNING_KEY:-}" ]]; then
    CANTERA_SIGNING_KEY="$(head -c 32 /dev/urandom | base64 | tr -d '\n')"
fi

if [[ -z "$RUNTIME_PASSWORD" ]]; then
    RUNTIME_PASSWORD="$(head -c 32 /dev/urandom | base64 | tr -d '\n')"
fi

# S-03. Create or refresh cantera_app and apply the pending migrations before the service starts.
# The owner connection travels only in the worker's environment; it is removed before the API
# starts and is never written to the service configuration or the world-readable unit files.
RUNTIME_FILE="$(mktemp)"
chmod 600 "$RUNTIME_FILE"

if ! ConnectionStrings__Default="$CONNECTION" CANTERA_RUNTIME_PASSWORD="$RUNTIME_PASSWORD" \
    CANTERA_RUNTIME_CONNECTION_FILE="$RUNTIME_FILE" \
    "$WORKER" --ensure-runtime-role >/dev/null; then
    rm -f "$RUNTIME_FILE"
    echo "The worker could not create the runtime role cantera_app." >&2
    exit 1
fi

RUNTIME_CONNECTION="$(cat "$RUNTIME_FILE")"
rm -f "$RUNTIME_FILE"

if [[ "$RUNTIME_CONNECTION" != Host=* ]]; then
    echo "The worker did not return the runtime connection string." >&2
    exit 1
fi

if ! ConnectionStrings__Default="$CONNECTION" "$WORKER" --migrate >/dev/null; then
    echo "The worker could not apply the database migrations." >&2
    exit 1
fi

echo "Runtime role cantera_app ready (NOSUPERUSER NOBYPASSRLS) and schema migrated."

cat > "$INSTALL_PATH/appsettings.Production.json" <<JSON
{
  "AllowedHosts": "cantera.local;localhost",
  "ConnectionStrings": {
    "Default": "$RUNTIME_CONNECTION"
  },
  "Tls": {
    "Host": "cantera.local",
    "Port": $TLS_PORT,
    "CertificatePath": "$CERT",
    "CertificatePassword": "$CERT_PASSWORD"
  },
  "Database": { "MigrateOnStart": false },
  "Tenant": { "Slug": "$TENANT_SLUG" },
  "Auth": { "SigningKey": "$CANTERA_SIGNING_KEY" },
  "Storage": { "Root": "$STORAGE" },
  "License": { "Path": "$LICENSE" },
  "Logging": { "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" } }
}
JSON

chown -R "$SERVICE_USER":"$SERVICE_USER" "$INSTALL_PATH"
# The configuration carries the signing key and the certificate password; the certificate is a
# private key. Only the service account and root read them.
chmod 600 "$INSTALL_PATH/appsettings.Production.json"
chmod 640 "$CERT"

# The backup needs the owner to pg_dump, but the service units are world-readable. Keep that
# credential in a root-only EnvironmentFile that systemd reads before dropping to the service user.
mkdir -p /etc/cantera
(
    umask 077
    printf 'ConnectionStrings__Default=%s\nStorage__Root=%s\n' "$CONNECTION" "$STORAGE" \
        > /etc/cantera/backup.env
)
chmod 600 /etc/cantera/backup.env

cat > "/etc/systemd/system/$SERVICE_NAME.service" <<UNIT
[Unit]
Description=Cantera recruitment
After=network-online.target postgresql.service
Wants=network-online.target

[Service]
Type=simple
WorkingDirectory=$INSTALL_PATH
# The service account is unprivileged; binding 443 is the only capability it needs.
AmbientCapabilities=CAP_NET_BIND_SERVICE
CapabilityBoundingSet=CAP_NET_BIND_SERVICE
ExecStart=$API
User=$SERVICE_USER
Environment=ASPNETCORE_ENVIRONMENT=Production
Restart=always
RestartSec=5

[Install]
WantedBy=multi-user.target
UNIT

cat > "/etc/systemd/system/$WORKER_NAME.service" <<UNIT
[Unit]
Description=Cantera notification worker and scheduled jobs
After=network-online.target postgresql.service $SERVICE_NAME.service
Wants=network-online.target

[Service]
Type=simple
WorkingDirectory=$INSTALL_PATH
# On boot the API applies the pending migration; a worker that starts first only logs a column
# error and retries. The wait keeps the unit quiet and deterministic, and the worker's own retry
# remains as the safety net if the API restarts later.
ExecStartPre=/bin/sh -c 'for attempt in \$(seq 1 60); do curl -kfs -o /dev/null "https://localhost:$TLS_PORT/api/v1/health/ready" && exit 0; sleep 2; done; exit 1'
ExecStart=$WORKER --worker --slug $TENANT_SLUG
User=$SERVICE_USER
Environment=ASPNETCORE_ENVIRONMENT=Production
Restart=always
RestartSec=5

[Install]
WantedBy=multi-user.target
UNIT

cat > "/etc/systemd/system/$SERVICE_NAME-backup.service" <<UNIT
[Unit]
Description=Cantera daily backup

[Service]
Type=oneshot
Environment=ASPNETCORE_ENVIRONMENT=Production
EnvironmentFile=/etc/cantera/backup.env
Environment=CANTERA_BACKUP_DIR=$BACKUPS
ExecStart=$INSTALL_PATH/scripts/backup.sh
User=$SERVICE_USER
UNIT

cat > "/etc/systemd/system/$SERVICE_NAME-backup.timer" <<UNIT
[Unit]
Description=Cantera daily backup at the configured hour

[Timer]
OnCalendar=*-*-* 02:00:00
Persistent=true

[Install]
WantedBy=timers.target
UNIT

systemctl daemon-reload
systemctl enable "$SERVICE_NAME"
systemctl start "$SERVICE_NAME"

echo "Waiting for the API..."
READY=0
for _ in $(seq 1 60); do
    if curl -k -s -o /dev/null --fail "https://localhost:$TLS_PORT/api/v1/health/ready"; then
        READY=1
        break
    fi
    sleep 2
done

if [[ "$READY" -ne 1 ]]; then
    echo "The API did not answer /health/ready within 120 seconds." >&2
    journalctl -u "$SERVICE_NAME" --no-pager -n 40 >&2 || true
    exit 1
fi

systemctl enable --now "$WORKER_NAME"
systemctl enable --now "$SERVICE_NAME-backup.timer"

echo "API and worker are running (version ${VERSION:-unknown})."
echo "Next: provision the tenant with $WORKER --provision and activate the licence from Administración."
