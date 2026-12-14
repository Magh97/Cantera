#!/usr/bin/env bash
# Runs the integration suite in chunks of test classes. The suite starts one PostgreSQL
# container per class; one long process exhausts Docker halfway through, so each chunk gets
# its own `dotnet test` process and stopped containers are pruned between groups.
#
# CI builds first: bash scripts/test-integration.sh --no-build
# Local:           bash scripts/test-integration.sh
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
project="$root/tests/Cantera.IntegrationTests/Cantera.IntegrationTests.csproj"
chunk_size="${CHUNK_SIZE:-8}"
skip_build=0
list_only=0

while [[ $# -gt 0 ]]; do
    case "$1" in
        --chunk-size)
            chunk_size="$2"
            shift 2
            ;;
        --no-build)
            skip_build=1
            shift
            ;;
        --list)
            list_only=1
            shift
            ;;
        *)
            echo "Unknown argument: $1" >&2
            exit 2
            ;;
    esac
done

if ! [[ "$chunk_size" =~ ^[0-9]+$ ]] || [[ "$chunk_size" -lt 1 ]]; then
    echo "The chunk size must be at least 1." >&2
    exit 2
fi

if [[ "$skip_build" -eq 0 ]]; then
    echo "Building the integration tests..."
    if ! dotnet build "$project" -v q; then
        echo "The integration tests did not build." >&2
        exit 1
    fi
fi

list_file="$(mktemp)"
# `dotnet test --list-tests` answers -1 on some SDKs even when it lists correctly, so the
# content is what decides, not the exit code.
dotnet test "$project" --no-build --list-tests > "$list_file" || true

mapfile -t classes < <(
    sed -n 's/^[[:space:]]*Cantera\.IntegrationTests\.\([A-Za-z0-9_]*\)\..*/\1/p' "$list_file" |
        sort -u
)
rm -f "$list_file"

if [[ "${#classes[@]}" -eq 0 ]]; then
    echo "No integration test classes were found." >&2
    exit 1
fi

echo "Found ${#classes[@]} classes; chunks of $chunk_size."

if [[ "$list_only" -eq 1 ]]; then
    printf '%s\n' "${classes[@]}"
    exit 0
fi

total_chunks=$(( (${#classes[@]} + chunk_size - 1) / chunk_size ))
failed=()

for ((i = 0; i < ${#classes[@]}; i += chunk_size)); do
    chunk=("${classes[@]:i:chunk_size}")
    index=$((i / chunk_size + 1))
    filter=""

    for class_name in "${chunk[@]}"; do
        [[ -n "$filter" ]] && filter+="|"
        filter+="FullyQualifiedName~Cantera.IntegrationTests.$class_name"
    done

    echo "Chunk $index/$total_chunks: ${chunk[*]}"

    if ! dotnet test "$project" --no-build --filter "$filter" -v q; then
        failed+=("chunk $index")
        echo "Chunk $index failed." >&2
    fi

    docker container prune --force > /dev/null 2>&1 || true
    sleep 2
done

if [[ "${#failed[@]}" -gt 0 ]]; then
    echo "The integration suite failed in: ${failed[*]}" >&2
    exit 1
fi

echo "All integration chunks passed."
