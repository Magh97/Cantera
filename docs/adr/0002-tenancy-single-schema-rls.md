# ADR-0002 — One schema, tenant_id and row-level security

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

The same codebase must serve a single-tenant on-premise install and a hosted multi-tenant service. The first client buys an installation; the business model assumes more clients later. Retrofitting isolation after the schema exists is a rewrite of every query.

## Decision

- One schema. `tenant_id uuid not null` on every table except `tenant`.
- PostgreSQL row-level security with one policy per table, reading `current_setting('app.tenant_id')`.
- The tenant is set with `set local` inside the request transaction; the worker sets it per job.
- Every query also filters explicitly. RLS is the guarantee, not the only line.
- A single-tenant install holds exactly one tenant row, and the isolation test runs in both modes.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Schema per tenant | Strong isolation, but migrations become N scripts and a failed migration on one tenant is a new operational problem for one person |
| Database per tenant | Maximum isolation, but backup, restore and upgrade cost multiplies with every client, and the hosted mode becomes a fleet |
| No tenancy at all, one install per client | Simplest today, makes the hosted service a rewrite; the schema would have no tenant column to add later without touching every query |
| Tenant filter only in application code | One missing `where` is a cross-tenant leak; a policy in the database cannot be forgotten |

## Consequences

- Every table carries a column that is redundant in a single-tenant install. Accepted: it costs 16 bytes and buys the business model.
- Integration tests must always open a tenant session; a test that forgets it sees zero rows, which fails loudly.
- Reporting queries must not run as a superuser, which bypasses RLS by default.
- Provisioning is a real operation, not an afterthought (TEN-07).

## Acceptance criteria

With two tenants seeded, the same unfiltered `select` executed under each tenant session returns exactly that tenant's rows, and a session with no tenant set returns zero rows.
