# T-138. A real issuer for the browser suite. The realm travels in the image because a bind mount
# from the host is not available in every Docker Desktop setup (the same reason the certificate
# lives in a volume), and the profile must raise the provider with one command.
FROM quay.io/keycloak/keycloak:26.0

COPY realm-cantera.json /opt/keycloak/data/import/
