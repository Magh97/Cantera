# Changelog

All notable changes to this documentation set. Format follows Keep a Changelog; versioning follows the release slices.

## [Unreleased]

### Added

- The complete design set for the recruitment system: requirements, non-functional targets, architecture, schema, API contract, UI specification, design system, security design, critical flows, technical specification, traceability, operations runbook, roadmap, glossary.
- 143 functional requirements across 17 modules, with the intake questionnaire as its own module.
- 42 non-functional targets in 8 groups, each with a measurement method.
- 44 tables with row-level security, UUIDv7 identifiers and `numeric(19,4)` money.
- 118 API operations declared in `docs/api/openapi.yaml` before implementation.
- Nine architecture decision records, each with the alternatives that were rejected.
- The first wave decomposed into 48 atomic tasks across `0.0.1`, `0.1.1`, `0.1.2` and `0.1.3`.
- The four documentation gates the set references, written as four Python scripts under `.agents/skills/docs-pipeline/` with no third-party dependency.
- The solution scaffold (T-001): five .NET projects, four test projects, React 19 with Vite 7 and TypeScript strict, one publication script and two CI workflows.

### Changed

- The staff roster entered scope as a minimal registry rather than an HR master, after the request to know who asked for a change of a subordinate and who left.
- The screening module grew from knockout questions per vacancy to a versioned questionnaire tree with dependent questions and job-specific sections.
- The publication model was defined as rendered text plus a record, not an integration, after reviewing the partner requirements of LinkedIn and Indeed.
- Client linting is oxlint rather than the ESLint plugin chain: one binary, no config to maintain, and the project has no custom rule to carry.

### Decided

- Stack: .NET 10, React 19, PostgreSQL 18, one self-contained binary (ADR-0001).
- Tenancy: single schema, `tenant_id` and row-level security from the first migration (ADR-0002).
- Contract: recorded evidence with a content hash, no electronic signature in v1.0 (ADR-0003).
- Licence: signed file, offline validation, no phone-home (ADR-0005).
- Plan: rolling wave, `v0.0` and `v0.1` task-ready, the rest declared.

### Open

- Product name verification before v0.1 (P32).
- E-signature provider if a client's legal team requires one.
- Uptime target for the hosted mode before v1.0.
