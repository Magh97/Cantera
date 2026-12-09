#!/usr/bin/env bash
# Builds the one binary the installation runs: API + SPA in wwwroot, Release, self-contained.
#
#   bash scripts/perf/publish.sh
#
# Use it before api.sh on WSL/Linux. The output is artifacts/perf, which is what the NFR
# measurement runs: the same artifact the installer ships, not `dotnet run`.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
out="$root/artifacts/perf"

command -v dotnet >/dev/null 2>&1 || {
  echo "dotnet is required." >&2
  exit 1
}

command -v npm >/dev/null 2>&1 || {
  echo "npm is required to build the SPA." >&2
  exit 1
}

case "$(uname -m)" in
  x86_64|amd64) runtime="linux-x64" ;;
  aarch64|arm64) runtime="linux-arm64" ;;
  *) echo "Unsupported architecture: $(uname -m)" >&2; exit 1 ;;
esac

echo "Building the SPA..."
cd "$root/web"
if [[ -f package-lock.json ]]; then
  npm ci
else
  npm install
fi
npm run build

echo "Publishing the API for $runtime..."
rm -rf "$out"
cd "$root"
dotnet publish src/Cantera.Api/Cantera.Api.csproj \
  -c Release -r "$runtime" --self-contained true -o "$out"

mkdir -p "$out/wwwroot"
cp -R "$root/web/dist/." "$out/wwwroot/"

echo "Published to $out"
echo "  Binary: $out/Cantera.Api"
echo "  SPA:    $out/wwwroot/index.html"
