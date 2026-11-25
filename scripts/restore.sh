#!/usr/bin/env bash
# Restores a dump into a clean PostgreSQL, timed, and records the rehearsal.
# SYS-03 and NFR-3.1. The Linux twin of scripts/restore.ps1.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DESTINATION="${CANTERA_BACKUP_DIR:-$ROOT/backups}"
CONTAINER="${CANTERA_RESTORE_CONTAINER:-cantera-restore}"
PORT="${CANTERA_RESTORE_PORT:-5433}"
DUMP="${1:-$(ls -1t "$DESTINATION"/cantera-*.dump 2>/dev/null | head -n1)}"

[ -n "$DUMP" ] && [ -f "$DUMP" ] || { echo "No dump found in $DESTINATION. Run scripts/backup.sh first." >&2; exit 1; }

SIZE_MB=$(awk "BEGIN {printf \"%.2f\", $(stat -c%s "$DUMP") / 1048576}")
echo "Rehearsing a restore of $(basename "$DUMP") ($SIZE_MB MB) into a clean PostgreSQL..."

docker rm --force "$CONTAINER" >/dev/null 2>&1 || true
docker run --detach --name "$CONTAINER" \
    --env POSTGRES_PASSWORD=restore --env POSTGRES_DB=cantera \
    --publish "$PORT:5432" postgres:18-alpine >/dev/null

cleanup() { docker rm --force "$CONTAINER" >/dev/null 2>&1 || true; }
trap cleanup EXIT

for _ in $(seq 1 60); do
    if docker exec "$CONTAINER" pg_isready --username postgres --dbname cantera >/dev/null 2>&1; then break; fi
    sleep 1
done

docker cp "$DUMP" "$CONTAINER:/tmp/restore.dump" >/dev/null

STARTED=$(date +%s)
docker exec "$CONTAINER" pg_restore --username=postgres --dbname=cantera --no-owner --no-privileges --exit-on-error /tmp/restore.dump
ELAPSED=$(( $(date +%s) - STARTED ))

ROWS=""
for table in tenant user_account role user_role refresh_token audit_log; do
    COUNT=$(docker exec "$CONTAINER" psql --username=postgres --dbname=cantera --tuples-only --no-align --command "select count(*) from $table;")
    ROWS="$ROWS · ${COUNT} $table"
done

LINE="$(date '+%Y-%m-%d %H:%M:%S')  dump=$(basename "$DUMP")  size=$SIZE_MB MB  duration=${ELAPSED}s  rows=${ROWS# · }"
echo "$LINE" >> "$DESTINATION/restore.log"
echo "$LINE"
echo "RTO target is 8 h; this rehearsal took ${ELAPSED} s."
