# Hosted reverse proxy and WAF (G8)

`cantera.conf.example` is a starting Nginx configuration for a hosted deployment. It is not a
product component and does not replace the provider's WAF or bot protection: it terminates public
TLS, keeps Kestrel private, overwrites the forwarding headers the API trusts, applies outer rate
and method limits, and shows where ModSecurity with the OWASP Core Rule Set (or a cloud WAF) is
loaded in blocking mode.

## Checklist

1. Copy `cantera.conf.example` to `/etc/nginx/conf.d/cantera.conf` and replace:
   - `server_name` and the TLS certificate/key with the tenant hosts and a wildcard or per-host
     certificate.
   - `upstream cantera_backend` with the private address of Kestrel (compose: `app:8443`).
   - `proxy_ssl_trusted_certificate` with the CA that signed Kestrel's certificate.
2. Enable ModSecurity + OWASP CRS or the provider's WAF in blocking mode. Block OWASP rules,
   credential stuffing on `/api/v1/auth/*` and `/api/v1/portal/auth`, and oversized bodies; allow
   `/api/v1/health/*` without authentication or bot challenges.
3. Configure the API with `ForwardedHeaders:KnownProxies` set to the proxy address, `AllowedHosts`
   limited to the public tenant hosts and `Hosts:BaseDomain` for the hosted hostnames.
4. Do not publish the app's Kestrel port. Do not cache authenticated responses or cookies, and do
   not log full query strings. Keep the application's own rate limits active (they are defence in
   depth, not the outer edge).
5. Validate the config with `nginx -t` before reloading, and alert on blocked-request spikes and
   429s.

The app's own controls (S-09 OIDC egress, S-11 limits/pool, S-14 URL fragments, G1 upload scan,
G3 dual control, G4 audit digest) stay active behind the proxy.
