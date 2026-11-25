#!/usr/bin/env bash
# Backs up the database and the storage directory, prunes old copies and writes a log line.
# SYS-02. The Linux twin of scripts/backup.ps1; same format, same retention.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DESTINATION="${CANTERA_BACKUP_DIR:-$ROOT/backups}"
RETENTION="${CANTERA_BACKUP_RETENTION:-30}"
MONTHLY="${CANTERA_BACKUP_MONTHLY:-12}"
CONNECTION="${ConnectionStrings__Default:-Host=localhost;Port=5432;Database=cantera;Username=cantera;Password=cantera}"

mkdir -p "$DESTINATION"
STAMP="$(date +%Y%m%d-%H%M%S)"
DUMP="$DESTINATION/cantera-$STAMP.dump"

value() {
    printf '%s' "$CONNECTION" | tr ';' '\n' | grep -i "^$1=" | head -n1 | cut -d= -f2- || true
}

export PGHOST="$(value Host)"; PGHOST="${PGHOST:-localhost}"
export PGPORT="$(value Port)"; PGPORT="${PGPORT:-5432}"
export PGDATABASE="$(value Database)"; PGDATABASE="${PGDATABASE:-cantera}"
export PGUSER="$(value Username)"; PGUSER="${PGUSER:-cantera}"
export PGPASSWORD="$(value Password)"

STARTED=$(date +%s)
echo "Backing up $PGDATABASE on $PGHOST:$PGPORT to $DESTINATION..."
pg_dump --format=custom --no-owner --no-privileges --file="$DUMP"

STORAGE="none"
if [ -n "${Storage__Root:-}" ] && [ -d "$Storage__Root" ]; then
    cp -a "$Storage__Root" "$DESTINATION/storage-$STAMP"
    STORAGE="yes"
fi

# Retention: the last N dailies plus the last copy of each of the last M months.
if [ "$(ls -1 "$DESTINATION"/cantera-*.dump 2>/dev/null | wc -l)" -gt 0 ]; then
    ls -1t "$DESTINATION"/cantera-*.dump 2>/dev/null | tail -n +$((RETENTION + 1)) | while read -r old; do
        month="$(date -r "$old" +%Y-%m)"
        latest_of_month="$(ls -1t "$DESTINATION"/cantera-*.dump | while read -r f; do
            if [ "$(date -r "$f" +%Y-%m)" = "$month" ]; then echo "$f"; break; fi
        done)"
        months_kept="$(ls -1t "$DESTINATION"/cantera-*.dump | while read -r f; do date -r "$f" +%Y-%m; done | sort -u | head -n "$MONTHLY" | grep -cx "$month" || true)"
        if [ "$old" != "$latest_of_month" ] || [ "$months_kept" -eq 0 ]; then
            rm -f "$old"
        fi
    done
fi

ELAPSED=$(( $(date +%s) - STARTED ))
SIZE_MB=$(awk "BEGIN {printf \"%.2f\", $(stat -c%s "$DUMP") / 1048576}")
LINE="$(date '+%Y-%m-%d %H:%M:%S')  dump=$(basename "$DUMP")  size=$SIZE_MB MB  duration=${ELAPSED}s  storage=$STORAGE"
echo "$LINE" >> "$DESTINATION/backup.log"
echo "$LINE"

