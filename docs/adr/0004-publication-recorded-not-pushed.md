# ADR-0004 — Publication is rendered and recorded, not pushed through job-board APIs

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

The client asked to publish on LinkedIn, Indeed, Facebook and other channels. Each has a different posture: LinkedIn and Indeed require partner approval and a commercial agreement; Facebook has no public jobs API. A single part-time author cannot maintain four integrations that each break on their own schedule.

## Decision

- A publication channel catalog with four built-in entries and unlimited custom ones.
- A publication template per channel: title pattern, body template, character limit, required fields.
- The system renders the text, enforces the limit and records the publication: channel, date, URL or reference, status and cost.
- No outbound call to any job board. The recruiter copies the text and records the URL.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Integrate LinkedIn and Indeed from v0.3 | Partner approval is outside our control and can take months; the product would be blocked on someone else's queue |
| Scrape or automate the posting | Violates the terms of service and breaks on any layout change |
| A generic "webhook" per channel | Moves the integration problem to the client without solving it |
| No template, free text only | The channel limit and the required fields are exactly what the template enforces; free text returns `PUBLICATION_TOO_LONG` at the worst moment |

## Consequences

- The recruiter does one manual paste per channel. That is the accepted cost of not being blocked.
- Cost per hire is recorded per publication, so the report has real numbers (RPT-03).
- Source attribution depends on the intake routing or on the recruiter's choice; a channel that cannot be attributed shows as `Otro`.
- When a partner integration becomes possible, it is an adapter behind `IPublicationPublisher` and a new ADR.

## Acceptance criteria

Three publications on three channels produce three rendered texts within each channel's limit, three records with URL and date, and a source report that attributes the applications to those channels.
