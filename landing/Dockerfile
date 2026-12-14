# syntax=docker/dockerfile:1

# The marketing site is static: Vite builds it once, nginx serves the result. It is not part of
# the on-premise binary (ADR-0001); this image exists so the site can be raised next to the rest
# of the stack with one command, and so the hosted deployment has a shape to grow into.
#
#   docker build --build-arg VITE_DEMO_ENDPOINT=https://forms.example/api/demo -t cantera-landing .
#   docker run --rm -p 8080:8080 cantera-landing

# -------------------------------------------------------------- client
FROM node:22-alpine AS build

WORKDIR /src

# Restore before copying the source so a copy change does not invalidate the package layer.
COPY package.json package-lock.json ./
RUN npm ci

COPY . .

# Vite inlines the demo endpoint at build time. Empty is a supported value: the form simulates
# success and says so on screen.
ARG VITE_DEMO_ENDPOINT=""
ENV VITE_DEMO_ENDPOINT=$VITE_DEMO_ENDPOINT

RUN npm run build

# ------------------------------------------------------------- runtime
# Unprivileged variant: the master process runs as uid 101 and listens on 8080, so the image
# never needs root and the host can map any port to it.
FROM nginxinc/nginx-unprivileged:1.29-alpine AS runtime

COPY --from=build /src/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=4s --start-period=5s --retries=3 \
    CMD wget --quiet --tries=1 --spider http://127.0.0.1:8080/healthz || exit 1
