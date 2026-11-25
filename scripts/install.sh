#!/usr/bin/env bash
# Registers the published API as a systemd unit.
#
# One executable, one service (NFR-8.4). Run as root from the repository root:
#     sudo ./scripts/install.sh /opt/cantera
#
# The certificate, the connection string and the storage directory must exist
# before the service can start (OPERATIONS.md).
set -euo pipefail

PUBLISH_PATH="${1:-/opt/cantera}"
CONNECTION="${2:-Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera}"
REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SERVICE_NAME="cantera"
SERVICE_USER="cantera"
BINARY="$PUBLISH_PATH/Cantera.Api"

if [[ ! -x "$BINARY" ]]; then
    echo "Not found or not executable: $BINARY. Run scripts/publish.ps1 first." >&2
    exit 1
fi

if ! id "$SERVICE_USER" >/dev/null 2>&1; then
    useradd --system --home "$PUBLISH_PATH" --shell /usr/sbin/nologin "$SERVICE_USER"
    echo "Created the service account $SERVICE_USER."
fi

chown -R "$SERVICE_USER":"$SERVICE_USER" "$PUBLISH_PATH"

cat > "/etc/systemd/system/$SERVICE_NAME.service" <<UNIT
[Unit]
Description=Cantera recruitment
After=network-online.target postgresql.service
Wants=network-online.target

[Service]
Type=notify
WorkingDirectory=$PUBLISH_PATH
ExecStart=$BINARY
User=$SERVICE_USER
Environment=ASPNETCORE_ENVIRONMENT=Production
Restart=always
RestartSec=5
# The worker is the same binary with --worker; it arrives with T-002 in the roadmap
# and is enabled by a second unit in v0.2.

[Install]
WantedBy=multi-user.target
UNIT

systemctl daemon-reload
systemctl enable --now "$SERVICE_NAME"

# SYS-02: the daily dump is a timer, not a job inside the service.
cat > "/etc/systemd/system/$SERVICE_NAME-backup.service" <<UNIT
[Unit]
Description=Cantera daily backup

[Service]
Type=oneshot
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ConnectionStrings__Default=$CONNECTION
ExecStart=$REPO_DIR/scripts/backup.sh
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
systemctl enable --now "$SERVICE_NAME-backup.timer"

echo "Installed. Verify with:"
echo "    curl https://cantera.local/api/v1/health/live"
echo "    systemctl list-timers | grep $SERVICE_NAME-backup"
