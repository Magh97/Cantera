# ADR-0008 — The recruiter captures the intake questionnaire

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

The intake questionnaire — general questions plus job-specific ones, with dependent questions — is answered before hiring. The natural product is a link the candidate opens. But a public form needs an expiring token, rate limiting, resubmission, identity assumptions and a second consent flow, on a product whose first client has not signed yet.

## Decision

- In v0.2 the **recruiter** captures the answers during the screening call, in the authenticated interface.
- The questionnaire definition is a versioned entity: general per tenant, job-specific per job template.
- The candidate never receives a link and never authenticates.
- A candidate-facing platform is declared as a **separate product**, not a v1.0 requirement; it can reuse the same questionnaire definition.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Signed one-use link per application | Feasible, but adds a public route, token lifecycle, rate limiting and an abuse surface before the first client exists |
| Public form with the vacancy id as identifier | The identifier is guessable and the form is enumerable; a questionnaire can contain health-adjacent questions |
| Paper form scanned and attached | No evaluation, no knockout, no searchable answers; the feature would be a file cabinet |
| Candidate account | Contradicts the premise that candidates are outside the boundary (P27) |

## Consequences

- The recruiter is the only writer of answers, which is also the audit trail: who asked and when.
- A candidate cannot correct an answer directly; the recruiter re-captures, and the previous screening decision is versioned.
- The questionnaire engine is the reusable asset for the later platform; the capture screen is not.
- Question wording must be readable aloud, because it is asked in a call.

## Acceptance criteria

A Driver application answer "no licence" sets the result to `failed` through a knockout, and a Developer application with no certifications keeps the result and shows a red flag, both captured by a recruiter without a candidate session.
