#!/usr/bin/env bash
# Starts the PostgreSQL 18 the perf API uses on the WSL/Linux host. It mirrors dev-db.ps1:
# the same container name, database and credentials the refresh scripts expect, published on
# 5432 so the API on the distro host reaches it at localhost.
#
#   bash scripts/perf/db.sh
set -euo pipefail

container="${CONTAINER:-cantera-postgres}"
port="${PORT:-5432}"

command -v docker >/dev/null 2>&1 || {
  echo "docker is required; install Docker Engine inside WSL." >&2
  exit 1
}

running="$(docker ps --filter "name=^/${container}$" --filter 'status=running' --format '{{.Names}}')"
if [[ "$running" == "$container" ]]; then
  echo "PostgreSQL is already running in $container."
  exit 0
fi

if [[ -n "$(docker ps --all --filter "name=^/${container}$" --format '{{.Names}}')" ]]; then
  echo "Starting the existing container $container..."
  docker start "$container" >/dev/null
else
  echo "Creating PostgreSQL 18 in $container on port $port..."
  docker run --detach \
    --name "$container" \
    --env POSTGRES_DB=cantera \
    --env POSTGRES_USER=cantera \
    --env POSTGRES_PASSWORD=cantera \
    --publish "${port}:5432" \
    --volume cantera-postgres-data:/var/lib/postgresql \
    postgres:18-alpine >/dev/null
fi

echo 'Waiting for PostgreSQL to accept connections...'
for _ in $(seq 1 30); do
  if docker exec "$container" pg_isready --username cantera --dbname cantera >/dev/null 2>&1; then
    echo 'Ready: Host=localhost;Port=5432;Database=cantera;Username=cantera'
    exit 0
  fi
  sleep 1
done

echo 'PostgreSQL did not become ready within 30 seconds.' >&2
exit 1
