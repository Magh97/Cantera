# ADR-0005 — Offline licence, no phone-home

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

The product is sold per installation with a perpetual licence. Most clients will run it on a server inside their network, some of them without reliable outbound internet. A licence check that calls home turns the vendor's availability into the client's downtime, and a client who blocks egress cannot use what they bought.

## Decision

- A signed licence file, read from disk, containing tenant, seats, issue date and expiry.
- Validation is local: verify the signature against an embedded public key, check the dates and the seat count.
- No outbound connection for licensing, ever. `POST /license/activate` reads the uploaded file and stores it.
- On expiry or invalid signature, sign-in is blocked with `LICENSE_INVALID` and read-only export stays available.

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Online activation with a licence server | The client's process stops when our server is down or their egress is closed; support cost moves to us |
| Phone-home heartbeat every 30 days | Detects revocation and lets us enforce subscription, but the failure mode is a client who cannot work on day 31 |
| Hardware fingerprint binding | Breaks on a legitimate hardware replacement and generates support tickets for zero revenue protection |
| No licence at all, honour system | The product is sold; an unsigned install is a product anyone can resell |

## Consequences

- A determined customer can patch the binary. Accepted: the licence is a commercial control, not a security boundary.
- Seat counting is enforced at the application level, which can be bypassed; it exists to make the honest use visible, not to stop the dishonest one.
- Support can diagnose a licence with a file and a date, without a network.
- A subscription model later needs a reprint of the licence file, not a new architecture.

## Acceptance criteria

With all egress blocked, a valid licence file starts the service and allows sign-in; an expired one returns `LICENSE_INVALID` on sign-in while `POST /exports` still works.
