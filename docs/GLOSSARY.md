# Glossary

The domain vocabulary, the Spanish term the interface uses, and the terms deliberately avoided because two names for one concept is how a schema grows two tables.

**Related:** [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`SCHEMA.md`](SCHEMA.md) · [`SPEC.md`](SPEC.md)

---

## 1. Core terms

| Term | Spanish (UI) | Definition |
| :--- | :--- | :--- |
| **Tenant** | Organización | One company's isolated data set. One row in `tenant`, one policy per table |
| **Headcount request** | Solicitud de plaza | The document that asks to open a position: new or replacement, with budget and justification. The unit of approval |
| **Replacement request** | Solicitud de reemplazo | A headcount request justified by a recorded termination of a named employee |
| **Job template** | Plantilla de puesto | The reusable definition: purpose, description, responsibilities, skills, salary band, reporting position and hiring documents. Versioned |
| **Position** | Cargo | A place in the organization chart, with a reporting line and a single-headcount flag. Distinct from the person who holds it |
| **Organizational unit** | Unidad | A node of the org tree: direction, department, area |
| **Org chart** | Organigrama | The structure rendered three ways over the same data — table, tree and graph — with one selected unit and the reporting chain highlighted. The graph expands one level per click, never in full |
| **Employee** | Empleado | A person on the roster, holding a position. Not a candidate, not a user |
| **Termination** | Baja | The end of an employment, typed voluntary or involuntary, with date and reason. Frees the position |
| **Vacancy** | Vacante | An approved request turned into something to fill: openings, channels, frozen template snapshot |
| **Publication** | Publicación | The record that a vacancy's text was posted on a channel: date, URL, status, cost. Not an API call |
| **Publication channel** | Canal | LinkedIn, Indeed, Facebook, Otro, or a custom one |
| **Intake** | Recepción | One CV arriving, by mailbox or upload, before it is attached to a candidate. The queue unit |
| **Candidate** | Candidato | A person who applied. Exists outside authentication |
| **Application** | Postulación | The link between one candidate and one vacancy. It carries the stage, the source and the outcome |
| **Prospect** | Prospecto | A person in a vacancy's pipeline, from reception to hire: they aspire to a place on the team. In the schema it is a candidate plus an application; the vacancy list counts prospects, the candidate list counts records |
| **Screening** | Filtro | The first evaluation: questionnaire answers, knockout result, summary |
| **Intake questionnaire** | Cuestionario de ingreso | General questions plus job-specific ones, with dependent questions. Versioned and attached to a vacancy |
| **Knockout question** | Pregunta eliminatoria | A question whose failing answer sets the screening result to failed |
| **Red flag** | Bandera | A question whose answer marks the application for review without changing the result |
| **Pipeline stage** | Etapa | One of eight ordered states of an application. Six active, two terminal |
| **Finalist** | Finalista | An application that passed interviews and is comparable side by side |
| **Offer** | Oferta | Salary, start date, contract type and benefits, with a validity window |
| **Contract registration** | Registro de contrato | Storing the signed file, its hash, the signer and the date. Not a signature performed by the system |
| **Hiring documents** | Documentos de contratación | The checklist attached to a job template: required or optional per type |
| **Source channel** | Origen | The channel an application came through, used by the source report |
| **Time to fill** | Tiempo de cobertura | Business days from request approval to contract registration |
| **Business day** | Día hábil | A weekday that is not a holiday in the tenant's calendar |
| **Folio** | Folio | The human-readable consecutive identifier of a request or vacancy |
| **Row-level security** | Aislamiento por fila | The PostgreSQL policy that makes a tenant's rows invisible to another tenant |

## 2. Terms with a precise boundary

| Term | Means here | Does not mean |
| :--- | :--- | :--- |
| **Recruitment** | The whole process, from request to filled vacancy | Onboarding, payroll, personnel file |
| **Hiring** | The moment the contract is registered and the vacancy closes | The first day of work |
| **Offer accepted** | A recorded response with evidence | A signed contract |
| **Filled** | Vacancy closed at zero openings | A person started working |
| **Roster** | Minimal work identity: number, name, position, unit, manager, status | Salary, national ID, address, medical data |
| **Termination** | The end of employment, voluntary or involuntary | A resignation letter, a settlement or a payroll action |
| **Screening** | Questionnaire plus knockout, captured by the recruiter | A background check or a psychometric test |
| **Publication** | A record that the text was posted | An automatic post through a platform API |

## 3. Terms deliberately avoided

| Avoided | Use instead | Why |
| :--- | :--- | :--- |
| Postulante / aplicante | Prospecto, in a vacancy; Candidato, for the record | The person in a pipeline is a prospect because they aspire to a place; the record that survives vacancies is a candidate |
| Plaza / puesto / vacante used interchangeably | Solicitud de plaza, cargo, vacante | Three different objects: the request, the position, the opening |
| Recurso humano | Personal / empleado | It names a department, not the people |
| Selección | Filtro / entrevista | "Selección" covers five stages and hides which one failed |
| Sueldo | Salario bruto mensual | Salary is compared against a band and quoted with a period and a currency |
| Baja definitiva | Baja voluntaria / involuntaria | The type changes the report and the conversation |
| Currículum / CV / resumen | CV | One spelling in the UI, one column name in the schema |
| Cliente (for the candidate) | Candidato | The candidate is not the customer; the company is |
| Contrato firmado en el sistema | Contrato registrado | The system records; it does not sign (ADR-0003) |
| Dashboard | Inicio | The Spanish interface names the screen, not the pattern |
| Diagrama de organización | Organigrama | One word for a view that has three modes |
| Usuario (for the employee) | Empleado / usuario | An employee may not have an account; a user may not be an employee |

## 4. Identifiers in prose

| Prefix | Domain |
| :--- | :--- |
| `TEN` | Tenant, settings, licence |
| `IAM` | Users, roles, session |
| `AUD` | Audit |
| `ORG` | Units, positions, roster |
| `TPL` | Job, publication and document catalogs |
| `REQ` | Headcount request and approval |
| `JOB` | Vacancy and publication |
| `CVS` | Intake |
| `CAN` | Candidate |
| `SCR` | Questionnaire and screening |
| `PIP` | Pipeline |
| `ITV` | Interviews |
| `OFF` | Offer |
| `CTR` | Contract and hiring documents |
| `NOT` | Notifications |
| `RPT` | Reports |
| `SYS` | Health, backup, update |

Business rules use `RN`, decisions use `ADR`, tasks use `T`. They are never requirements and the traceability check ignores them on purpose.
