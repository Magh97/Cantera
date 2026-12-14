# UI specification

Twenty-seven screens in five areas. Every screen has its loading, empty, error and edge state specified, because the empty state is a screen and the error is where the user is already frustrated.

**Related:** [`DESIGN-SYSTEM.md`](DESIGN-SYSTEM.md) · [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`API.md`](API.md) · [`FLOWS.md`](FLOWS.md)

---

## 1. Application shell

| Element | Rule |
| :--- | :--- |
| Left rail | Five areas: Inicio, Solicitudes, Vacantes, Candidatos, Catálogos. Administration appears only with the Administrador role |
| Top bar | Tenant name and logo, global search, user menu with role list |
| Breadcrumb | Always present below the top bar on any screen deeper than an area root |
| Toasts | Bottom right, one at a time, 6 seconds; an error toast stays until dismissed |
| Error display | The API `code` is shown as a secondary line under the message, with the `correlationId` in a copy button. No generic "algo salió mal" |
| Loading | Skeleton blocks shaped like the content. No spinner anywhere |
| Permission | A control the user cannot use is not rendered. A disabled control with no explanation is not used |

## 2. Session

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Login` | Email and password, a verification code, enrollment, or the directory | Idle · submitting · `INVALID_CREDENTIALS` · `MFA_CODE_INVALID` · `ACCOUNT_LOCKED` with remaining minutes · `LICENSE_INVALID` · `OIDC_*` | One field error at a time, attached to the field. The lockout message states the exact unlock minute. A code is asked only when the account has a factor, whether it signed in with a password or through the directory; an administrator without one sees the secret once. The directory button appears only when the tenant has one configured |

Password reset is administrator-issued. There is no self-service recovery in v1.0: the product runs inside a company, and the administrator is one message away.

## 3. Home

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Dashboard` | What needs attention today | Loading · empty (first week) · partial · error | Four blocks: requests awaiting my approval, overdue applications, interviews today, vacancies open without candidates. Each block links to its filtered list |
| `Approvals inbox` | Pending decisions for the signed-in approver | Empty ("No hay solicitudes esperando tu decisión. La siguiente llegará por correo.") · list · error | Approve and reject inline; rejection opens a reason field with a 10-character minimum |

The dashboard empty state is the first thing a new tenant sees. It explains how to create the first request instead of reporting zero.

## 4. Requests

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Request list` | Filter by status, unit, requester, date | Loading · empty · error · `unrouted` filter | Columns: folio, kind, unit, position, headcount, status chip, days in state |
| `New request` | Wizard: kind, template, headcount, budget, justification | Step validation · saving · `REQUEST_INCOMPLETE` · draft restored | Four steps; the draft autosaves. Choosing "replacement" requires selecting a terminated employee and shows the inherited position and exit date read-only |
| `Request detail` | Full request with approval trail | Loading · not found · error · terminal states | The trail shows each level, actor, role, decision, reason and timestamp. An approved request shows the conversion button; a converted one shows the vacancy link |
| `Decision dialog` | Approve or reject | Confirming · `APPROVAL_OUT_OF_ORDER` · `FORBIDDEN` | The dialog names the level being decided and the approver it expects |

## 5. Vacancies

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Vacancy list` | Open, paused, closed | Loading · empty · error | Status and unit filters in the query string, so a filtered list is a link; chips by status; days open; the prospect total and the split by pipeline stage, so a vacancy says where its people are without opening it. The total and each stage chip open the pipeline, the chip with that stage as the only column |
| `New vacancy` | From an approved request | Template preview · `VACANCY_TEMPLATE_REQUIRED` | Shows the template snapshot that will be frozen: responsibilities, band, documents |
| `Vacancy detail` | Publication and control | Loading · no channels · published · paused · closed | Renders the text per channel with a copy button and a character counter. Recording a publication asks for URL and cost |
| `Questionnaire attach` | General and job questionnaire versions | No questionnaire · attached · version mismatch | Shows which version each application answered when the questionnaire is versioned |
| `Pipeline` | Kanban by stage | Loading · empty · overdue flags · error | Cards show name, source, days in stage, screening result, red flag. A move is drag or keyboard; an illegal move is not offered |

The pipeline is the screen a recruiter lives in. It loads as a list on narrow screens and as columns on wide ones, with the same data and the same actions.

## 6. Catalogs

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Job templates` | List and filter | Loading · empty · error | Shows version, band, document count, vacancies using it |
| `Job template editor` | Purpose, description, responsibilities, skills, band, reporting position, documents | Unsaved changes · `SALARY_BAND_INVALID` · version warning | Editing a template used by a vacancy shows: "Las vacantes existentes conservan su versión". Responsibilities are reorderable by keyboard |
| `Publication channels` | Channels and their templates | Empty · error | Built-in channels are deactivatable, not deletable. The character counter uses the real limit of the channel |
| `Document types` | Hiring document catalog | Empty · error | A type used by a template cannot be deleted, only deactivated |
| `Org units` | Tree | Loading · empty · error | Reparenting that would create a cycle is blocked before submit with the reason |
| `Positions` | Flat list with reporting line | Empty · `ORG_CYCLE` · error | Shows the holder count and whether the position is single-headcount |
| `Org chart` | The same structure in table, tree and graph mode | Loading · empty (before import) · `CHART_TOO_LARGE` with the node count · selected unit · position without holder · node collapsed with hidden count | The mode is a view state, not a route: switching keeps the selected unit and the expanded set. The graph opens with the company node only; each click reveals one level and never auto-expands. The graph is never the only way to read the structure: the table carries the same information in text. Selecting a position highlights the chain upward and lists direct reports |
| `Staff roster` | Employees by unit, position and status | Loading · empty (before import) · error | Search by name or employee number; termination action in the row menu |
| `Employee detail` | Assignment, manager, history | Loading · not found · terminated | A terminated employee shows a banner with type, date and reason, and the replacement request link if one exists |
| `Termination dialog` | Type, date, reason | `TERMINATION_INVALID` | Explains that the position is freed and that a replacement request can be created next |
| `Roster import` | CSV upload | Preview · per-row errors · success | Shows the header it expects and refuses the whole file when the header is incomplete |

## 7. Candidates

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Intake queue` | Unrouted CVs, oldest first | Empty ("El buzón está al día. Los CVs nuevos aparecerán aquí en menos de dos minutos.") · list · sync running · error | Row shows sender, subject, received time, file, duplicate badge. Actions: route, reject |
| `Candidate search` | Name, email, stage, source | Empty · no match · error | Results show current application and stage, not a flat person list |
| `Candidate detail` | Profile, timeline, applications, documents | Loading · anonymized · blocked · error | Timeline is chronological with actor and timestamp. The erase action is behind a confirmation that names what is deleted and what is kept |
| `Merge dialog` | Two candidates into one | Preview of what moves · conflict warning | Shows the count of applications and documents that will move before confirming |

## 8. Evaluation

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Questionnaire list` | General and per-template questionnaires | Empty · error | Shows version, question count, dependencies count |
| `Questionnaire editor` | Questions, order, type, flags, conditions | Drag reorder · invalid condition · unsaved | A dependent question is indented under its parent and shows its condition in words: "Se muestra si «¿Tienes alergia?» = Sí" |
| `Screening capture` | Answer the merged questionnaire | Required missing · knockout result · red flag | Hidden questions are not rendered. A knockout answer warns immediately, before submitting |
| `Interview agenda` | Upcoming interviews by day | Empty · conflict · error | Conflicts are shown on the candidate before submission |
| `Interview feedback` | Five competencies, recommendation, comment | Draft · submitted · resubmitted | 1–5 scale with the anchor text per value, not bare numbers |
| `Finalist comparison` | Side-by-side | Fewer than two finalists · loading | Columns: screening, weighted score, stage days, source, interview count |

## 9. Closing

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Offer` | Create, extend, record response | Band warning · override reason · expired | The band is visible next to the salary field; an out-of-band value shows the override path instead of a dead end |
| `Contract` | Checklist and registration | Missing documents · complete · tampered · registered | The checklist is grouped required first. The register button is disabled with the reason listed, not silently |
| `Contract verify` | Hash result | Match · mismatch | A mismatch is a warning banner with the correlation ID and the recommendation to call support |

## 10. Analysis and administration

| Screen | Purpose | States | Constraints |
| :--- | :--- | :--- | :--- |
| `Reports` | Six standard reports plus terminations | Loading · empty period · error | Every report states its period and its definition in one line under the title |
| `Users and roles` | Accounts and role sets | Empty · `EMAIL_ALREADY_EXISTS` · error | Six roles as checkboxes with a one-line description each |
| `Settings` | Tenant record, SLA, retention, SMTP, mailbox, backup, directory | Saved · test send result · error | Secrets are write-only: the field never returns the stored value |
| `License` | Status and activation | Active · expiring · `LICENSE_INVALID` | Shows seats, issue date and expiry with the exact day |
| `Security` | Second factor of the account | Inactive · secret shown · active · `MFA_CODE_INVALID` | The secret is shown once; an account with a factor asks for its code at sign-in |
| `Audit` | Query and inspect | Empty · filtered · error | Read-only. The before/after view is a two-column diff, not raw JSON |

## 11. Cross-screen rules

| Rule | Applies to |
| :--- | :--- |
| Every list has a defined sort and a stable page size | All lists |
| Under 760 px a record list is a card list, not a horizontal table; a true matrix keeps its grid and scrolls inside the sheet with a visible hint | All lists |
| Under 760 px the navigation is a fixed bottom bar of four daily areas plus Más; the sheet is the area index and the account menu, and the bar keeps the current area visible | All screens |
| Every action that changes state asks for confirmation only when it is irreversible or destructive | Terminations, merges, erasures, contract registration |
| Every form preserves the draft on navigation away, and says so | Request wizard, template editor, feedback |
| Every date is shown in the tenant timezone with the timezone name on hover | All screens |
| Every empty state says what will appear and what to do next | All lists |
| Every error shows the code and the correlation ID | All screens |
| Focus moves to the first invalid field on submit | All forms |
| A screen with no permission is absent from the rail, not shown and blocked | All areas |
