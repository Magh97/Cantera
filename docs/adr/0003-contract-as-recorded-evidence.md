# ADR-0003 — A signed contract is recorded evidence, not an electronic signature

- **Status:** Accepted
- **Date:** 2026-11-24
- **Deciders:** Author

## Context

The requested process ends with "firma de contrato". That phrase can mean two products: a system that records a contract signed elsewhere, or a system that performs a legally valid electronic signature. The second requires a certificate authority, timestamping and evidence retention under Mexican regulations; it is its own regulated product.

## Decision

- The system stores the signed file, its content hash, the signature date, the signer name and the uploader.
- Reading the contract recomputes the hash and returns `CONTRACT_TAMPERED` when it differs.
- A port, `IContractSignatureProvider`, exists with no implementation. An integration is an adapter, not a schema change.
- The user interface says "contrato registrado", never "firmado en el sistema".

## Alternatives considered and rejected

| Alternative | Why rejected |
| :--- | :--- |
| Integrate an advanced e-signature from v0.3 | Requires a provider contract, a certificate, timestamping and a legal review before the first client; it would delay the closing flow by months |
| Store a scanned image with no hash | No way to show the file was not replaced; the evidence claim would be empty |
| Store the file and a database row without recomputation | A hash that is never verified is a number, not a control |

## Consequences

- The product cannot claim legal validity of the signature. The offer letter and the contract say where the signature happened.
- A client whose legal team rejects a scanned signed PDF needs a new ADR and an adapter; the schema does not move.
- The hash is computed at upload. An actor with both database and storage access can replace both; this is a declared gap (SECURITY G4, G6).

## Acceptance criteria

A contract registered with a PDF returns the same hash on every read; replacing the stored bytes without updating the row returns `CONTRACT_TAMPERED`.
