# ADR-0009 — A minimal staff roster, not an HR master

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

The process needs two facts about the workforce: who is the direct manager of the person a request is about, and which employee's exit justifies a replacement. Without a roster, both become free-text fields that nobody maintains. With a full HR system, the product grows into payroll and personnel files it was never scoped to own — and those carry legal obligations of their own.

## Decision

- Own a **minimal roster**: employee number, name, work email, position, unit, optional manager override, hire date, status, termination type, date and reason.
- Derive the reporting line from the position hierarchy; the override exists for the exception, not the rule.
- Never store salary, national ID, home address, emergency contacts, medical data or payroll data.
- No synchronisation with an HRIS or payroll in v1.0. A CSV import is the onboarding path.
- A termination frees the position; it does not automatically create a replacement request.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Capture the replaced person as free text | The most error-prone field in the system; it cannot link to a position, a manager or a report |
| Full HR module | Payroll and personnel files are a different product with different legal weight, and the client already has one |
| Read the roster from the client's HRIS | Requires an integration per client before the first sale; P28 excludes integrations |
| No roster, approvals by role only | "Who approved for this dependant" disappears; any Aprobador could approve anything |

## Consequences

- The roster will drift from payroll if nobody maintains it. Mitigation: the CSV import, and the fact that a vacancy cannot be created without an approved request that names a real employee.
- The product holds personal data of current employees, outside the candidate consent flow. It is limited to work identity, and the retention rule is "while employed plus the audit period".
- Rehiring creates a new employee record with the same number only after the previous one is archived; the unique constraint is on the active number.
- An HRIS integration later is an adapter over the import contract.

## Acceptance criteria

A manager requests a replacement for a direct report: the request names the terminated employee, inherits the position and the exit date, and the approval chain resolves the manager from the roster without a manually entered name.
