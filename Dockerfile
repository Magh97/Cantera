# syntax=docker/dockerfile:1

# This image is for development and for the hosted mode (v1.0). It is **not** the
# on-premise install: ADR-0001 says the client's host gets one self-contained binary and
# a service registration, with no Docker. Shipping this to a client would contradict the
# decision that makes the product installable by one part-time author.
#
# The app terminates TLS itself, so the certificate is mounted at runtime (`/app/certs`)
# rather than baked in: a private key in an image layer is a key you have published.

# ---------------------------------------------------------------- client
FROM node:22-alpine AS web

WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

# ----------------------------------------------------------------- build
# Pinned to the SDK the repository asks for in global.json, so a restore here and a restore on a
# developer machine resolve the same packages.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build

WORKDIR /src
COPY global.json Directory.Build.props .editorconfig ./

# Restore before copying the source so a code change does not invalidate the package layer.
COPY src/Cantera.Api/Cantera.Api.csproj src/Cantera.Api/
COPY src/Cantera.Application/Cantera.Application.csproj src/Cantera.Application/
COPY src/Cantera.Domain/Cantera.Domain.csproj src/Cantera.Domain/
COPY src/Cantera.Infrastructure/Cantera.Infrastructure.csproj src/Cantera.Infrastructure/
COPY src/Cantera.Worker/Cantera.Worker.csproj src/Cantera.Worker/
COPY src/Cantera.Api/packages.lock.json src/Cantera.Api/
COPY src/Cantera.Application/packages.lock.json src/Cantera.Application/
COPY src/Cantera.Domain/packages.lock.json src/Cantera.Domain/
COPY src/Cantera.Infrastructure/packages.lock.json src/Cantera.Infrastructure/
COPY src/Cantera.Worker/packages.lock.json src/Cantera.Worker/
RUN dotnet restore src/Cantera.Api/Cantera.Api.csproj --locked-mode \
 && dotnet restore src/Cantera.Worker/Cantera.Worker.csproj --locked-mode

COPY src/ src/
RUN dotnet publish src/Cantera.Api/Cantera.Api.csproj -c Release --no-restore -o /app/publish \
 && dotnet publish src/Cantera.Worker/Cantera.Worker.csproj -c Release --no-restore -o /app/worker

# --------------------------------------------------------------- runtime
# 10.0.16, not the floating 10.0 tag: the runtime packages through 10.0.15 carry CVE-2026-128145
# (a crafted JSON/CBOR payload consumes CPU; high severity). This is the runtime the app actually
# ships, so the patch belongs in the base image and not only in the package graph.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS runtime

WORKDIR /app

# curl only for the healthcheck; the image carries no shell tooling beyond the runtime.
RUN apt-get update \
 && apt-get install --yes --no-install-recommends curl \
 && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./
COPY --from=build /app/worker ./worker
COPY --from=web /src/web/dist ./wwwroot

# Kestrel cannot bind a privileged port as a non-root user, so the container listens on
# 8443 and the host maps 443 to it. The certificate is about the name, never the port.
ENV Tls__Port=8443 \
    ASPNETCORE_ENVIRONMENT=Production

RUN useradd --create-home --uid 10001 cantera \
 && mkdir -p /app/storage \
 && chown -R cantera:cantera /app
USER cantera

EXPOSE 8443

HEALTHCHECK --interval=30s --timeout=4s --start-period=25s --retries=3 \
    CMD curl --fail --silent --show-error --insecure --header 'Host: cantera.local' \
        https://127.0.0.1:8443/api/v1/health/ready || exit 1

ENTRYPOINT ["dotnet", "Cantera.Api.dll"]
