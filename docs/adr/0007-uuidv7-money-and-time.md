# ADR-0007 — UUIDv7, numeric money and UTC instants

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

Three types carry most of the correctness risk in a recruitment system: identifiers that end up in URLs and exports, salaries that are compared against a band, and dates that decide an SLA in business days across a timezone.

## Decision

- **Identifiers:** `uuid` generated in the application as UUIDv7. Time-ordered, so the index does not fragment, and opaque enough to appear in a URL.
- **Money:** `numeric(19,4)`, currency on the tenant, never a float and never a per-row currency.
- **Time:** `timestamptz` in UTC. Presentation in the tenant timezone. Business-day arithmetic uses a per-tenant calendar with holidays.
- **Dates without time** (signature date, start date, termination date) are `date`, not midnight timestamps.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Auto-increment integers | Enumerable identifiers leak volume and make an export collision-prone when two tenants merge |
| UUIDv4 | Random distribution fragments the B-tree on every insert; UUIDv7 keeps locality |
| Float or `numeric(12,2)` for salary | Float rounds; two decimals cannot represent a band midpoint computed as a percentage |
| `timestamp` without timezone | Ambiguous at the DST boundary, which Mexico still has in some regions |
| Store the timezone per row | The tenant owns the timezone; per-row timezones make every report a join with a conversion |

## Consequences

- The application generates the identifier, so an insert has a value before the round trip.
- Every report converts to the tenant timezone once, at the edge, not per row.
- The calendar table is per tenant and seeded with the national holidays; a missing holiday shifts an SLA by a day.
- Money is serialised as a string in JSON to avoid the JavaScript number.

## Acceptance criteria

Inserting 100,000 rows keeps the primary-key index compact (no page split growth beyond 10%), and a salary of `12345.6789` round-trips through API and database without a change in the fourth decimal.
