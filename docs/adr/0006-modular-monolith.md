# ADR-0006 — Modular monolith, one process and one database

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

Seventeen modules, one author, on-premise delivery, a hosted mode later. The default advice for a product of this size is microservices; the default outcome for a single-author microservice system is a distributed system nobody can debug at 2 a.m.

## Decision

- One deployable binary, one database, one schema.
- Modules are folders with their own domain, application and infrastructure, and a declared dependency direction enforced by an architecture test.
- The worker is the same binary started with a flag, using PostgreSQL advisory locks for job exclusivity.
- No broker and no Redis: the outbox table is the queue and the database is the lock.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Microservices per domain | Network failures, versioned contracts and distributed transactions for a system whose peak is 50 users |
| Modular monolith with a message broker | A second stateful service to install on the client's host; RabbitMQ on-premise is an operational burden with no benefit at this volume |
| Single project, no module boundaries | Faster on day one, and by month six every query touches every table and nothing can be extracted or tested in isolation |
| Serverless | Contradicts on-premise delivery and the offline requirement |

## Consequences

- A module boundary is a test, not a convention: a cross-module entity reference fails the build.
- Scaling is vertical; the capacity target (NFR-2.5) is met on 4 vCPU and 8 GB.
- The hosted mode runs several tenants in one process, which is the reason RLS matters (ADR-0002).
- Extracting a module later is possible because it never reached into another module's tables.

## Acceptance criteria

An architecture test fails when a module references another module's EF entity or a table outside its declared set; the full suite passes with the current graph.
