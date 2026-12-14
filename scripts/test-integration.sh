#!/usr/bin/env bash
# Runs the integration suite in chunks of test classes. The suite starts one PostgreSQL
# container per class; one long process exhausts Docker halfway through, so each chunk gets
# its own `dotnet test` process and stopped containers are pruned between groups.
#
# CI builds first: bash scripts/test-integration.sh --no-build
# Local:           bash scripts/test-integration.sh
# With coverage:   bash scripts/test-integration.sh --no-build --coverage
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
project="$root/tests/Cantera.IntegrationTests/Cantera.IntegrationTests.csproj"
unit_project="$root/tests/Cantera.UnitTests/Cantera.UnitTests.csproj"
contract_project="$root/tests/Cantera.ContractTests/Cantera.ContractTests.csproj"
chunk_size="${CHUNK_SIZE:-8}"
skip_build=0
list_only=0
coverage=0
coverage_root="$root/artifacts/coverage"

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
        --coverage)
            coverage=1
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

    if [[ "$coverage" -eq 1 ]]; then
        if ! dotnet build "$unit_project" -v q || ! dotnet build "$contract_project" -v q; then
            echo "The unit or contract tests did not build." >&2
            exit 1
        fi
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

if [[ "$coverage" -eq 1 ]]; then
    rm -rf "$coverage_root"
    mkdir -p "$coverage_root"

    echo "Collecting coverage from the unit and contract suites..."
    if ! dotnet test "$unit_project" --no-build -v q \
        --collect "XPlat Code Coverage" --results-directory "$coverage_root/unit"; then
        echo "The unit suite failed while collecting coverage." >&2
        exit 1
    fi

    if ! dotnet test "$contract_project" --no-build -v q \
        --collect "XPlat Code Coverage" --results-directory "$coverage_root/contract"; then
        echo "The contract suite failed while collecting coverage." >&2
        exit 1
    fi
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

    test_args=(test "$project" --no-build --filter "$filter" -v q)

    if [[ "$coverage" -eq 1 ]]; then
        test_args+=(--collect "XPlat Code Coverage" --results-directory "$coverage_root/chunk-$index")
    fi

    if ! dotnet "${test_args[@]}"; then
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

if [[ "$coverage" -eq 1 ]]; then
    if ! python3 "$root/scripts/coverage/check.py" "$coverage_root"; then
        echo "The coverage ratchet failed: a critical path dropped below its floor." >&2
        exit 1
    fi
fi

echo "All integration chunks passed."
