# Critical flows

The flows that carry correctness, each with the path that fails. A flow without its failure path is a diagram of the happy case, and the happy case is not where the product breaks.

**Related:** [`SPEC.md`](SPEC.md) · [`API.md`](API.md) · [`ARCHITECTURE.md`](ARCHITECTURE.md) · [`SECURITY.md`](SECURITY.md)

---

## F1 · New position request to published vacancy

```mermaid
sequenceDiagram
  autonumber
  actor S as Solicitante
  participant A as API
  participant D as Database
  actor M as Jefe directo
  actor G as Dirección
  participant SMTP

  S->>A: POST /requests (kind=new, plantilla, headcount, presupuesto)
  A->>D: insert headcount_request (draft)
  S->>A: POST /requests/{id}/submit
  A->>D: valida justificación y presupuesto; status=pending_approval; congela campos
  A->>SMTP: notifica al jefe directo resuelto por línea de reporte
  M->>A: POST /requests/{id}/decision (approved, nivel 1)
  A->>D: request_approval(level 1); status sigue pending_approval
  G->>A: POST /requests/{id}/decision (approved, nivel 2)
  A->>D: request_approval(level 2); status=approved
  S->>A: POST /requests/{id}/vacancy
  A->>D: insert vacancy con snapshot de la plantilla
  A-->>S: 201 vacancy (open)
```

| Failure | Response | State after |
| :--- | :--- | :--- |
| Justification shorter than 40 characters | `REQUEST_INCOMPLETE` | `draft`, nothing frozen |
| Level 2 decides before level 1 | `APPROVAL_OUT_OF_ORDER` | Unchanged |
| The actor is not the resolved approver | `FORBIDDEN` | Unchanged |
| Rejection with a reason | `rejected`, round closed | Resubmission starts round + 1 |
| Second conversion of the same request | `REQUEST_ALREADY_CONVERTED` | One vacancy only |
| No active holder in the parent position | Level 1 falls back to the tenant approver | Shown in the request payload |

## F2 · Replacement after a termination

```mermaid
sequenceDiagram
  autonumber
  actor R as Reclutador
  participant A as API
  participant D as Database
  actor M as Jefe del área

  R->>A: POST /employees/{id}/terminate (voluntary, fecha, motivo)
  A->>D: employee.status=terminated; puesto liberado; audit_log
  M->>A: POST /requests (kind=replacement, replaces_employee_id)
  A->>D: valida que el empleado esté terminado y comparte puesto
  A->>D: hereda posición y fecha de salida
  M->>A: POST /requests/{id}/submit
  A->>D: pending_approval
  Note over A,D: la cadena de aprobación es la misma que F1
```

| Failure | Response | Why it matters |
| :--- | :--- | :--- |
| The employee is still active | `REPLACEMENT_EMPLOYEE_REQUIRED` | A replacement without a termination is a new position wearing the wrong name |
| The employee's position differs from the requested one | `VALIDATION_FAILED` | Otherwise the replacement would silently move the job |
| Termination date in the future | `TERMINATION_INVALID` | Planned exits are outside v1.0 |
| The requester is not in the employee's chain | `NOT_IN_REPORTING_CHAIN` | A manager cannot repost someone else's team |

## F3 · CV intake from mailbox to candidate

```mermaid
sequenceDiagram
  autonumber
  participant W as Worker
  participant MB as Buzón IMAP
  participant A as API
  participant S as IStorage
  participant D as Database
  actor R as Reclutador

  W->>MB: poll cada 2 minutos
  MB-->>W: mensajes con adjunto
  W->>A: valida tipo por contenido y tamaño
  alt rechazado
    A->>D: intake(rejected, FILE_REJECTED)
  else aceptado
    A->>A: calcula hash
    A->>D: busca stored_file por hash
    alt existe
      A->>D: intake(duplicate) apuntando al archivo existente
    else no existe
      A->>S: Put(tenant/scope/hash/name)
      A->>D: stored_file + intake(unrouted)
    end
  end
  R->>A: GET /intakes
  R->>A: POST /intakes/{id}/route (vacante, candidato nuevo o existente)
  A->>D: candidate + candidate_consent + intake(routed)
  A->>D: application en etapa recepción
```

| Failure | Response | State after |
| :--- | :--- | :--- |
| Executable renamed to `.pdf` | `FILE_REJECTED` at ingest | Intake `rejected`, nothing stored |
| Storage write fails after the row exists | Transaction rolls back | Retried by the worker on the next poll |
| Same CV from two senders | Two intakes, one file | Marked `duplicate`, deduplicated by hash |
| Vacancy paused | `VACANCY_STATE_INVALID` on route | Intake stays `unrouted` |
| Candidate blocked | `CANDIDATE_BLOCKED` | Intake stays `unrouted` with the reason visible |
| Consent not recorded | `CONSENT_REQUIRED` | Candidate is not created |

## F4 · Intake questionnaire with dependent questions

```mermaid
sequenceDiagram
  autonumber
  actor R as Reclutador
  participant A as API
  participant Q as Evaluador
  participant D as Database

  R->>A: GET /questionnaires?scope=general&scope=job
  A-->>R: preguntas ordenadas con sus condiciones
  R->>A: POST /applications/{id}/screen (respuestas)
  A->>Q: evalúa condiciones en orden
  Q-->>A: preguntas visibles
  alt falta una respuesta requerida visible
    A-->>R: 422 QUESTION_ANSWER_REQUIRED (código de pregunta)
  else respuestas completas
    A->>Q: evalúa knockout y red flag
    Q-->>A: result + flags
    A->>D: screening_decision (versión del cuestionario)
    A-->>R: 200 ScreeningResult
  end
```

Worked case: a Drivers vacancy asks "¿Cuentas con licencia de conducir?" with a knockout flag. The answer "No" sets the result to `failed`. A Developer vacancy asks "¿Tienes certificaciones?" with a red flag; the answer "No" leaves the result at `passed` and marks the application for review.

| Failure | Response | Note |
| :--- | :--- | :--- |
| Dependent question answered without its parent | The answer is discarded, not stored | Re-evaluation on read |
| Condition references a later question | `QUESTION_CONDITION_INVALID` at authoring time | Forward references have no evaluation order |
| Questionnaire edited after use | New version | Existing applications keep their version |
| Knockout failed but the approver wants to continue | Override with a reason | Audited, and the flag stays visible |

## F5 · Interview scheduling and feedback

```mermaid
sequenceDiagram
  autonumber
  actor R as Reclutador
  participant A as API
  participant D as Database
  actor P as Entrevistador

  R->>A: POST /applications/{id}/interviews (fecha, panel)
  A->>D: consulta solapamientos por entrevistador
  alt hay conflicto
    A-->>R: 409 INTERVIEW_CONFLICT (entrevista y dueño)
  else libre
    A->>D: interview + interview_panel
    A-->>R: 201
  end
  P->>A: POST /interviews/{id}/feedback (5 competencias, recomendación)
  A->>A: calcula promedio ponderado
  A->>D: interview_feedback(version 1)
  P->>A: POST /interviews/{id}/feedback (corrección)
  A->>D: version 2; conserva la 1; recalcula
```

| Failure | Response | State after |
| :--- | :--- | :--- |
| Overlapping slot | `INTERVIEW_CONFLICT` | Nothing created |
| Feedback before the interview | `VALIDATION_FAILED` | Nothing stored |
| Scores outside 1–5 | `VALIDATION_FAILED` | Nothing stored |
| Cancelling without a reason | `VALIDATION_FAILED` | Still scheduled |

## F6 · Offer with band override and expiry

```mermaid
sequenceDiagram
  autonumber
  actor R as Reclutador
  participant A as API
  actor G as Aprobador
  participant D as Database
  participant J as Job de expiración

  R->>A: POST /applications/{id}/offer (salario, inicio)
  alt salario dentro de banda
    A->>D: offer(draft)
  else fuera de banda
    A-->>R: 422 OFFER_OUT_OF_BAND
    G->>A: POST con override y motivo
    A->>D: offer con band_override_reason; audit_log
  end
  R->>A: POST /offers/{id}/extend
  A->>D: status=extended; expires_on = hoy + días hábiles
  alt candidato acepta a tiempo
    R->>A: POST /offers/{id}/response (accepted, evidencia)
    A->>D: status=accepted
  else vence
    J->>D: status=expired; notification_log
  end
```

| Failure | Response | State after |
| :--- | :--- | :--- |
| Override without a reason | `VALIDATION_FAILED` | Draft offer, not extended |
| Acceptance after expiry | `OFFER_EXPIRED` | `expired`, application unchanged |
| Two responses recorded | The second returns `CONFLICT` | First response wins |

## F7 · Contract registration and verification

```mermaid
sequenceDiagram
  autonumber
  actor R as Reclutador
  participant A as API
  participant D as Database
  participant S as IStorage

  R->>A: GET /applications/{id}/documents
  A-->>R: checklist (obligatorios y opcionales, presente o falta)
  R->>A: POST /applications/{id}/documents (tipo, archivo)
  A->>S: Put
  A->>D: hiring_document(version)
  R->>A: POST /applications/{id}/contract (archivo, fecha, firmante)
  A->>D: valida documentos obligatorios de la plantilla
  alt falta uno
    A-->>R: 422 HIRING_DOCUMENTS_MISSING (lista completa)
  else completo
    A->>S: Put contrato; calcula hash
    A->>D: contract + application=contratado + openings-1
    A->>D: si openings=0: vacancy closed, request filled
  end
  R->>A: GET /contracts/{id}/verify
  A->>S: OpenRead; recalcula hash
  A-->>R: 200 o 409 CONTRACT_TAMPERED
```

| Failure | Response | State after |
| :--- | :--- | :--- |
| Missing required document | `HIRING_DOCUMENTS_MISSING` with every missing type | Nothing registered |
| Start date before signature date | `VALIDATION_FAILED` | Nothing registered |
| Contract registered twice | `CONFLICT` | One contract |
| Stored file altered | `409 CONTRACT_TAMPERED` | Record returned with a warning flag, audited |

## F8 · Cross-tenant read attempt

```mermaid
sequenceDiagram
  autonumber
  actor U as Usuario del tenant A
  participant A as API
  participant D as Database

  U->>A: GET /candidates/{id_del_tenant_B}
  A->>D: set local app.tenant_id = A
  A->>D: select ... where id = :id
  D-->>A: 0 filas (política RLS)
  A-->>U: 404 NOT_FOUND
  Note over A,D: el mismo 404 que un id inexistente, para no filtrar existencia
```

| Failure | Response | Why |
| :--- | :--- | :--- |
| A query written without a tenant filter | Zero rows, not another tenant's rows | RLS is the guarantee, the filter is the second line |
| A worker job without a tenant | The job refuses to start | No transaction runs without `app.tenant_id` |
| A tenant id in the request body | Ignored and logged | The session is the only source of tenancy |

## F9 · Update and rollback on a client's server

```mermaid
sequenceDiagram
  autonumber
  actor O as Operador
  participant S as Servicio
  participant D as Database

  O->>D: pg_dump a archivo con fecha
  O->>S: detiene el servicio
  O->>S: reemplaza el ejecutable por la versión N+1
  O->>S: inicia el servicio
  S->>D: lee schema_version
  alt base adelantada al binario
    S-->>O: SCHEMA_AHEAD; no arranca
  else pendientes
    S->>D: aplica migraciones en una transacción
    S-->>O: arranca y sirve /health/ready 200
  end
  Note over O,D: si falla, se restaura el dump y se vuelve al binario anterior
```

| Failure | Response | Recovery |
| :--- | :--- | :--- |
| Migration fails halfway | The transaction rolls back | Fix and retry, or restore |
| Binary older than the schema | `SCHEMA_AHEAD`, refuses to start | Restore the dump, then the previous binary |
| Rollback needed after a day of use | Documented loss window: the day's business data | Restore the pre-update dump; the window is stated before the update, not after |

The rollback's data-loss window is the uncomfortable part and it is written down on purpose: pretending a rollback is free is how a client loses a day of approvals without warning.
