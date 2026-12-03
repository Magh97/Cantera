# Changelog

All notable changes to this documentation set. Format follows Keep a Changelog; versioning follows the release slices.

## [Unreleased]

### Added

- The receipt tables (T-049): `stored_file` names a file by its content hash, unique per tenant, and `intake` records one arrival of it — sender, subject, received instant and mailbox identifier, unique per tenant. The same CV twice is one file and two receipts, the second marked `duplicate`: it did arrive, and a queue that hides it cannot explain itself. A manual upload carries no message to collide with, and Postgres leaves its nulls out of the unique index.
- `--seed-catalogues --slug <slug>` fills the channels and document types a tenant is missing. Validating the container end to end found an installation provisioned before those catalogues existed with zero of both: the screens rendered empty lists and there was no way to repair it, because provisioning refuses to run a second time on purpose. The command adds what is absent and leaves everything else alone, so an old install becomes whole without touching a business row.
- `scripts/demo-seed.py` loads the evaluation data through the API — the structure, the roster, one published vacancy with three channels, two requests waiting for approval and a draft — so the container can be walked from end to end after `scripts/reset-dev-data.sql`. Python and not PowerShell because the copy is Spanish and Windows PowerShell reads a script without a BOM as ANSI: the demo shipped with "atencion" for a day.

### Changed

- The template editor carries the catalogue strip. It was the only catalogue screen without it, so leaving the editor meant the rail or the back button while every sibling offered the way across.
- `GET /requests/{id}` answers with the vacancy the request became, and the detail offers «Ver vacante» instead of a conversion the API can no longer do. The refusal was correct — `REQUEST_ALREADY_CONVERTED` with its code and correlation — but a screen that offers an action the backend will refuse teaches the reader the wrong thing about the record.

## [0.1.3] - 2026-12-03

Vacancies: the table that freezes its text, the render per channel and the publication record.

### Added

- Vacancies, channels and publications (T-037): the three tables arrive with the schema's rules — one vacancy per request, one channel per vacancy with the template that renders it, and a publication that claims to be `published` without a URL is refused. The vacancy keeps the template version and a frozen copy of its text in `jsonb`: a typed snapshot, not a reference, so revising the template next month cannot rewrite what candidates already read.
- Creating a vacancy (T-038): `POST /vacancies` takes an approved request, copies the text of the template it cites — name, purpose, description, band, responsibilities, skills and the hiring documents — and never reads that template again. The freeze is proven the hard way: the test creates the vacancy, rewrites the template into a second version, and reads the vacancy back with the first text intact. An unapproved request is `REQUEST_STATE_INVALID`, a request whose template was retired between the approval and the conversion is `VACANCY_TEMPLATE_REQUIRED` (a code the contract declared and the catalogue was missing), and a request that already became a vacancy is `REQUEST_ALREADY_CONVERTED`. The template catalogue now returns its document names, because a checklist frozen without the list is half a snapshot.
- Selecting a channel (T-039): `POST /vacancies/{id}/channels` binds a channel with the template that renders its text. The template must belong to that channel — the text is written for a character limit the other channel does not have — and the same channel twice is `VALIDATION_FAILED` on `channelId`, because nothing about the vacancy changed: the request asks for something already true. The unique index says the same thing for two calls that arrive together.
- Recording a publication (T-040): `POST /vacancies/{id}/publications` renders the text from the frozen snapshot — puesto, unidad, banda, responsabilidades, propósito, descripción y documentos — and refuses to publish when a placeholder has no value: `TEMPLATE_PLACEHOLDER_UNKNOWN` names it and nothing is stored, because a text that keeps a brace is a text a candidate will read and one that drops it silently is worse. The channel's character limit is checked against what was actually rendered, not against the sample the template was saved with — a position whose title is longer than the sample is exactly the drift the check exists for. A published record needs the address where it can be read, and the audit entry joins the insert because a publication is a critical action.
- Pausing, resuming and closing a vacancy (T-041): `POST /vacancies/{id}/pause` takes the action instead of guessing it from the state, so a retried "pause" on a paused vacancy fails rather than quietly resuming it; resuming also asks whether the request behind it is still approved. Closing is `filled` — no openings left — or `abandoned` with a reason, and neither closes over an active application: a candidate left waiting is a candidate the client hears about. `PATCH /vacancies/{id}` edits openings, target date and visibility while the vacancy is not closed, and openings cannot drop below the people already hired.
- Converting a request (T-042): `POST /requests/{id}/vacancy` is the same creation as `POST /vacancies`, hung where the plan put it, and the unique index makes the second conversion `REQUEST_ALREADY_CONVERTED` with one vacancy still in the table. Closing that vacancy as filled now fills the request in the same transaction, because REQ-09 wants the search to end when the chairs are taken and not when it is announced. And the cancellation guard T-031 had to defer finally has its fact: a request with a vacancy cannot be cancelled, and now the use case can ask instead of promising.
- Vacancy list and detail (T-043): `/vacantes` lists what is open with its days open and the places taken, and `/vacantes/{id}` shows the frozen text, the channels and every publication with its address, its date and its cost in one read — the criterion asks for three channels without a manual reload, and there is no reload. The request detail grows the button that produces a vacancy from an approved request and lands on it. A vacancy can be paused, resumed, or closed from the same page, with its outcome and reason.
- The per-channel renderer (T-044): the vacancy detail renders the text for each selected channel in a tab, with the template that produces it, the counter against the channel's limit, a button that copies exactly what is on screen and a panel that records the publication with its address and cost. The copy takes the same string the screen shows — one value, not two — so it cannot deliver something the reader did not read. A channel whose template cannot render — an unknown placeholder, a text over the limit — says so in its own tab instead of failing the page, because one broken template must not hide the three that work.

### Decided

- A vacancy freezes the template it cites and does not re-read it. That is not an optimisation: a candidate reading the announcement and a recruiter reading the vacancy must be reading the same text, and a template that mutates underneath rewrites what was already published. `VACANCY_TEMPLATE_REQUIRED` also covers a template retired between the approval and the conversion, which is the one window where the request remembers a version nobody can publish.

## [0.1.2] - 2026-12-02

Requests and approval: the two tables, the wizard, the inbox and the trail.

### Added

- The request and approval tables (T-027): a request carries its kind, unit, template, position, headcount, target start date, justification, monthly budget in `numeric(19,4)`, funding source, the person it replaces, the person it is raised for, and the round it stands on; an approval records one decision by one actor at one level of one round. Row-level security on both, the two indexes the approval inbox and the per-unit funnel read, and a unique key on (request, round, level) so a level cannot be decided twice.
- Raising a request (T-028): `POST /requests` creates a new-position or a replacement request in `draft`, open to the requester, the recruiter and the administrator. A replacement reads the departure instead of trusting the body — the employee must exist and be terminated, or the answer is `REPLACEMENT_EMPLOYEE_REQUIRED` — and it inherits that employee's position and exit date, so the vacancy it becomes is dated by what happened. The template must be the active one that belongs to the position, the justification needs forty characters, and the eight rules of the entity are covered by unit tests that never touch a database.
- Recording a termination (T-029): `POST /employees/{id}/terminate` takes the type, the date and the reason, refuses a date in the future — measured in the tenant's timezone, because a departure entered at eight in the evening in Mexico City is not tomorrow just because UTC rolled over — refuses a date before the hire date, a missing reason and a second departure. The position frees itself because occupancy counts active holders, and the audit entry is written in the same transaction as the change, with the row as it was read before it was touched.
- Submitting and deciding (T-030): `POST /requests/{id}/submit` moves a draft to `pending_approval` after judging completeness, and no route edits a request afterwards — that is the freeze. `POST /requests/{id}/decision` takes the level, so the second level before the first answers `APPROVAL_OUT_OF_ORDER` and writes no row; level 1 is the holder of the parent position, recognized by work email, level 2 is the direction role, a rejection needs ten characters, and each decision writes its row and its audit entry in one transaction. `GET /requests/{id}` returns the trail in order and who each pending level waits for.
- The manager of a position (ORG-04): `GET /positions` names the holder of its parent, and a root position answers with the tenant approver instead of an empty field. The rule lives once, in `ReportingLine`, so the chart, the position list and the approval chain cannot disagree about who is above whom.
- Resubmission and cancellation (T-031): a rejected request is reopened by the same route that submits a draft, and the round that was rejected stays in the trail with its own decision, its actor and its reason — a new round begins at 1 with its own order, so the second level cannot skip ahead again. Cancelling needs the requester or an administrator, a non-empty reason, and a request that has not become a vacancy; the request ends in `cancelled` and the reason lives in the audit entry, because the schema gives a cancellation no column.
- Asking for somebody else (ORG-09): `POST /requests` with `onBehalfOfEmployeeId` requires the signed-in account to be on the roster and somewhere above that employee, directly or through the line — the override when it is set, the holder of the parent position otherwise — or the answer is `NOT_IN_REPORTING_CHAIN`. The request's detail names the person and their boss, because "a favor de Ana" without "y su jefe es Beto" is a request the approver has to phone about.
- One holder per chair (ORG-11): the rule now holds at every door. A trigger locks the position, counts its active holders and refuses a second one, so two assignees arriving at the same instant cannot both read zero; the edit that moves somebody into an occupied chair answers `POSITION_OCCUPIED`; and an import whose file fills the same single chair twice reports it in the preview and in the run, because the preview now counts the rows the file itself has already placed instead of guessing from the database.
- The request wizard (T-034): four steps — kind and template, people, money, justification — with a draft that survives navigating away and says so on the screen. The draft is stored per account, not per browser, so the next person on the same machine does not open somebody else's half-written request. Choosing a replacement asks for the person who left and reads the chair and the exit date off their record in a sheet instead of offering two fields that could disagree with it; the template list follows the chair, and a chair without an active template says so and links to where one is created. The screen ends by creating the draft and offering to submit it, so `REQUEST_INCOMPLETE` and the API's refusals land on the field that has to be fixed.
- The approvals inbox (T-035): `GET /requests?awaitingMe=true` answers with the requests this account may decide, each saying which level is next and who that is; the mark is the same function the decision applies, so the tray cannot offer a decision the API would refuse. `/solicitudes` is now the tray, with a filter for everything, and the wizard moved to `/solicitudes/nueva`. The decision dialog names the level and the approver it was waiting for, and a rejection asks for the ten-character reason there. `notification_log` arrives with it: submitting, approving and rejecting queue a message for the next person in the same transaction as the decision, and the worker that sends them is the piece still owed.
- The request detail and its trail (T-036): `/solicitudes/{id}` shows what was asked, why, and who answered — each decision with its round, level, actor, the basis they decided on, the reason and the timestamp, in order. It is read-only because a request that left draft has no edit route: a screen with an edit button would be lying about what the API allows. The payload now carries the requester's name and the creation instant, which the ficha shows and the trail needs to be read as a sequence.

### Decided

- A replacement request must name an employee of the same tenant who has left, and a check constraint cannot prove that: the fact lives in another row. The rule is a `before insert or update` trigger that raises as a check violation with the constraint name set, so the refusal is distinguishable by a caller without parsing a sentence. SCHEMA.md now carries the trigger with the table it guards.
- The administrator does not decide an approval. Every other route lets one through on purpose, but an approval names the person the flow chose, and a decision by somebody else is evidence of a decision nobody made; an administrator who has to approve holds the role. The route is signed-in-only and the use case answers who may decide this level, because level 1 is a person resolved from the line and a role guard cannot name a person.
- The administrator does not bypass the reporting chain either. Asking for somebody is a claim about the org chart, and an administrator is not above everybody in it; if the chart is wrong, the chart is what has to be fixed.
- The notification is queued, not sent: `notification_log` is written inside the transaction that caused it, and a worker sends it afterwards. That is NFR-3.4 and also the only way a mail server can be down without an approval failing. The worker is not built yet; the rows are the promise it will read, already tenant-isolated and indexed for it.

## [0.1.1] - 2026-12-02

Twenty tasks: the catalogues every later screen reads from, the staff roster, the organisation tree, and the chart that shows it in three readings.

### Added

- The complete design set for the recruitment system: requirements, non-functional targets, architecture, schema, API contract, UI specification, design system, security design, critical flows, technical specification, traceability, operations runbook, roadmap, glossary.
- 143 functional requirements across 17 modules, with the intake questionnaire as its own module.
- 42 non-functional targets in 8 groups, each with a measurement method.
- 44 tables with row-level security, UUIDv7 identifiers and `numeric(19,4)` money.
- 118 API operations declared in `docs/api/openapi.yaml` before implementation.
- Nine architecture decision records, each with the alternatives that were rejected.
- The first and second waves decomposed into 75 atomic tasks across `0.0.1`, `0.1.1`, `0.1.2`, `0.1.3`, `0.2.1` and `0.2.2`.
- The four documentation gates the set references, written as four Python scripts under `.agents/skills/docs-pipeline/` with no third-party dependency.
- The solution scaffold (T-001): five .NET projects, four test projects, React 19 with Vite 7 and TypeScript strict, one publication script and two CI workflows.
- The host with TLS (T-002): Kestrel terminates TLS for `cantera.local`, the static client is served by the same binary, and the Windows and systemd install scripts are written.
- The first migration (T-003): seven tables, `uuid` keys, `timestamptz`, and `enable` plus `force` row-level security with one policy per table.
- The isolation test (T-004): a real PostgreSQL 18 in Testcontainers, an application role that is not the owner, and three tests over an unfiltered query.
- Sign-in with Argon2id (T-005): uniform refusal for an unknown account and a wrong password, five failures lock the account for fifteen minutes, and the pair is issued with the refresh token stored as a hash.
- The error envelope and its catalogue: every code in API.md mapped to its family's status in one place, with the correlation id that also appears in the log line.
- A provisioning seed in the worker (`--provision`), so a fresh install can sign in before TEN-07 owns the command.
- Single-use refresh tokens (T-006): rotation consumes the token with a conditional update, and a replay revokes the whole family, successor included. Access tokens carry a `jti`, so two issued in the same second are distinguishable in a log.
- A malformed request body answers `422 VALIDATION_FAILED` with `field: "body"` instead of escaping as a 500.
- Bearer validation with the signing key, and one guard for the whole API group (T-007): a route without a declared rule fails the build through an inventory test over the endpoint data source.
- `GET /auth/me`, `POST /auth/logout` and `GET /roles`. Sign-out revokes the family named by the token's `sid` claim, so one device does not end every session.
- Roles are read from the database on every request, so removing one takes effect on the next call instead of at token expiry (IAM-04). A deactivated account is refused before its token expires.
- The five fixed roles are seeded by provisioning and the first administrator holds Administrador.
- Readiness, liveness and version (T-008). Readiness runs `select 1` under a two-second ceiling and the version answers tenant, binary and applied migration, so a support call starts with one URL instead of a remote session.
- The connection pool is warmed once at startup: the first cold connection can take longer than the readiness ceiling and would have made the first probe after a restart a false negative.
- The shell and the sign-in screen (T-009) built only on the design system tokens: a numbered rail, a top bar with the account and its roles, and the four error states UI.md section 2 declares. The empty areas name the release that fills them instead of pretending.
- `Retry-After` on a locked account, so the sign-in screen can say the exact unlock minute without a second contract. Found by implementing the screen: the specification asked for the minute and the API did not send it.
- `scripts/check-slop.py`, the machine check for the prohibitions in `docs/DESIGN-SYSTEM.md` section 11, driven by `docs/prohibitions.lint.json`.
- The browser suite in `web/e2e` (Playwright plus axe): sign-in, the wrong-credential code, the shell with its roles, a reload that rotates the refresh token, and zero serious accessibility findings on the sign-in sheet.
- The backup and restore tools (T-010): `scripts/backup.ps1` and `backup.sh` dump with `pg_dump -Fc`, copy the storage directory, prune to 30 dailies plus 12 monthlies and write a log line; `scripts/restore.ps1` and `restore.sh` restore into a second, empty PostgreSQL, time it and record the row counts.
- The first measured rehearsal: 23 KB dump, 0.3 s, 1 tenant, 1 user, 5 roles and 22 refresh tokens recovered into a clean instance. Recorded in `OPERATIONS.md` section 4.4.
- The install scripts register the daily run: a Task Scheduler entry on Windows, a systemd timer on Linux.
- A container image and a compose stack for development and the hosted mode (v1.0), with the client built in the same file, a non-root user, a healthcheck against readiness and the certificate in a volume rather than an image layer. `ADR-0001` still forbids Docker on a client's host; the image is not the on-premise install.
- The organization tables (T-011): `org_unit` with its parent, `position` with the reporting line and the single-headcount flag, and `employee` with the roster fields and its termination as a state the constraints keep coherent. Each one carries the isolation policy, enabled and forced.
- A test that walks every table in the schema and fails when one is missing row-level security, so table forty-five cannot be the leak nobody reviewed.
- The units and positions endpoints (T-012): list, create and patch, with the cycle guard answered by one recursive walk up the tree. Reparenting a node to its own descendant returns `ORG_CYCLE` with the line untouched.
- `Patch<T>` for the three states of a PATCH field: absent leaves it, an explicit null clears it, a value sets it. Without it, "move this unit to the root" and "leave the parent alone" are the same request.
- The guard now binds the tenant for the request, so adapters read it from the session instead of a header.
- Error codes moved to the domain: the vocabulary of refusals is a domain concept, and the HTTP status stays in the application catalogue.
- The roster endpoints (T-013): list with filters, read one, add and patch. The employee number is unique per tenant and its refusal is `EMPLOYEE_NUMBER_TAKEN`; the unit follows the position instead of being a second opinion; the manager override accepts an explicit null, which means "derive it from the line".
- The single-headcount rule is enforced on both the add and the move, so the `POSITION_OCCUPIED` the contract declares cannot be bypassed by patching a person into an occupied chair.
- Enums leave the API as words. A test caught `"status": 0` for an active employee: the client would have had to guess what zero means.
- The roster import (T-014): semicolon separated with quoted fields, a header that is validated before anything else, a per-row result with the line number, and an upsert by employee number so a second import corrects the first instead of duplicating it. `?preview=true` runs the same resolution and validation and writes nothing, which is what makes the preview trustworthy: it is not a second code path guessing.
- User administration (T-015): list, read, create with a temporary credential, patch the name or the active flag, reset the password and replace the role set whole. Removing a role takes effect on the next request, because the guard reads the roles from the database instead of trusting the token.
- Two refusals protect the installation from its own administrator: an account cannot deactivate itself, and the last administrator cannot remove their own role.
- The audit writer (T-016) joins the transaction of the change it describes, so a rolled-back change leaves no evidence and a change without its entry is never committed. Role changes are the first thing it records, with actor, role, correlation id and before/after.
- The database refuses `UPDATE`, `DELETE` and `TRUNCATE` on `audit_log` through a trigger, with a hint that says what to do instead: record a correcting entry.
- The job template tables (T-017): the template with its band, version and author, its ordered responsibilities and its skills with the required flag. `job_template_salary_band` refuses a maximum below the minimum at the table, and `(tenant_id, name, version)` lets two versions of the same name coexist while a repeated one fails.
- Responsibilities and skills cascade with their template: they are parts of it, not records of their own, and they are the only cascades in the schema.
- The template catalog API (T-018): create, read and revise. A revision inserts version n+1 and retires n in one transaction, and the retired row stays readable with its band and its responsibilities — the mechanism a published vacancy depends on in T-038. The band answers `SALARY_BAND_INVALID` before the database has to, and the position title travels with the template.
- Money leaves the API as a string with four decimals. `24500.0000` arriving as `24500` is a salary nobody can audit.
- Publication channels and templates (T-019): the four channels are seeded per tenant and a custom one is added through the same catalogue; a template keeps its channel, its title and body patterns, its limit and the fields it needs.
- The limit is enforced when the template is saved, not when somebody pastes it: the template renders with the sample the client sends, or with empty placeholders — the shortest text it can ever produce — and a text over the limit is refused with `PUBLICATION_TOO_LONG` and nothing is stored.
- `PublicationRenderer` is shared with the vacancy that will use it in T-040: placeholders are `{name}`, a missing value is `TEMPLATE_PLACEHOLDER_UNKNOWN` naming it, and a partial text is never returned.
- Hiring document types and the checklist per template (T-020): six types seeded and a custom one through the same catalogue; the checklist is replaced whole, a type cannot appear twice, and `job_template_document` cascades with its template like the responsibilities do.
- Tenant settings (T-021): legal name, RFC, timezone, currency, offer validity, retention, SLA and approval levels, read on every use instead of cached at startup, so a change applies to the next operation without a restart. A timezone that does not exist and a third approval level are refused with the field.
- Retiring instead of deleting (T-022): `GET /org-units` and `GET /positions` take `?active=true|false`, the selection list stops offering a retired row, and no new position, employee or child unit can be created on one. What already points at it keeps resolving: a template whose position was retired still returns that position's title.
- The template catalogue and its editor (T-023): a table with version, band and document count, and an editor where the responsibilities reorder with the keyboard, the draft survives leaving the screen, and a refused band lands on the field that has to change. Saving produces a version and the list follows.
- The publication catalogue (T-024): one strip for the four catalogues, channels that are retired rather than deleted, and a publication template editor with a counter over the channel's real limit — the save is disabled before it is attempted and the message names the channel and the number. The document types screen marks the ones a template asks for.
- The roster screen and its import (T-025): a searchable list with position, manager and status, a detail with the termination banner, and an import whose preview announces the per-row outcome before writing anything — the same code path with the writes skipped. Rejections speak Spanish and carry the offending value, so the sentence is built where the language lives.
- The organization screen (T-026): the unit tree with reparent and retire, and the positions table with holder count and the single-headcount mark. The parent select never offers the unit itself or its descendants, so the cycle is refused by construction and the note says which units are missing.
- The chart endpoint (T-045): units nested with their positions and active holders, scoped to a unit when one is asked for, and `CHART_TOO_LARGE` with the count above five hundred positions instead of a tree that stops without saying so.
- The three chart modes (T-046): table, tree and graph over one response, with the mode as view state - switching keeps the selected scope and does not refetch, so the count in the header is the number all three draw. The graph is drawn at natural size with straight 1 px edges and scrolls, because a chart scaled to fit five hundred nodes is a chart nobody can read; T-048 collapses it one level at a time.
- Chart navigation (T-047): a unit in the tree is a button that asks the endpoint for that subtree, so the tree draws what the API answered and not a filter applied over a wider answer; a position highlights its whole reporting line upward in all three modes and lists its direct reports in the ficha, and clearing it returns to the root. The line is walked over `parentPositionId` in the same response, which is why the highlight and the endpoint cannot disagree. Units, positions and the graph's nodes are buttons in tab order, with the node's code and count painted rather than read so the name is announced once, and an axe scan of the screen finds nothing serious.
- Progressive graph expansion (T-048): the graph opens with the units in scope and nothing else, a click reveals that unit's immediate children and no deeper, and a closed branch carries the number of units it keeps hidden so a folded branch never looks like an empty one. The open set lives in the screen and not in the graph, which is why switching to the table and back returns the drawing as it was left. Closing a branch forgets everything under it: one click reveals one level, never a session.

### Changed

- The staff roster entered scope as a minimal registry rather than an HR master, after the request to know who asked for a change of a subordinate and who left.
- The screening module grew from knockout questions per vacancy to a versioned questionnaire tree with dependent questions and job-specific sections.
- The publication model was defined as rendered text plus a record, not an integration, after reviewing the partner requirements of LinkedIn and Indeed.
- Client linting is oxlint rather than the ESLint plugin chain: one binary, no config to maintain, and the project has no custom rule to carry.
- TLS is terminated by Kestrel with the client's certificate rather than by a proxy in front (T-002). One binary and one service registration (NFR-8.4) beats a second component; a proxy stays optional for clients that already run one.
- A refresh token presented for a deactivated account revokes its family and answers `UNAUTHORIZED`, a code the refresh row in API.md does not name. The alternative was answering `TOKEN_EXPIRED` for an account that was disabled on purpose, which would send the user to the wrong place.
- `GET /roles` is implemented ahead of its 0.1.1 slot. T-007 cannot prove FORBIDDEN without one route that requires a specific role, and inventing a route outside the contract would have been worse than implementing one that is already declared.
- The browser suite lives in `web/e2e` rather than `tests/Cantera.E2E`: a SPA is tested with the Playwright runner that already knows how to serve and rebuild it, and two Playwright setups would be one too many. `SCAFFOLD.md` is updated.
- The anti-slop rule for pills matched `999%` but not `999px`, which is how a pill is actually written. Corrected in the rules file.
- `ORG_CYCLE` was named in the task plan and declared as a 409 in the contract, but missing from the error table in API.md and from the catalogue. Added in the state family.
- The package lock files carried `win-x64` because the publication script restored with a runtime identifier; a locked restore without one failed with `NU1004`, which is exactly what a Linux CI would have done. Publication no longer writes the locks and they are generated without a runtime.
- The compose stack builds the image it runs. A `docker build -t cantera:dev` and a compose service without `image:` produce two images, and the healthcheck edit never reached the container.
- Two rail colours failed WCAG AA and it took a scan of a full screen to see it: the folio of the active area read 4.42:1 on the manila band and the version line 2.71:1 on paper. The active folio takes `--folio-deep` and the version `--ink-muted`; `--ink-faint` is for disabled text, which neither of them is.
- The check that keeps a request from naming the same person as the one it replaces and the one it is raised for was written `on_behalf_of_employee_id is distinct from replaces_employee_id`, and that operator says two empty columns are equal, so it refused every request that names neither — which is every new-position request. It is the first row the browser test tried to write. The rule is now "not the same person": either column empty, or both different. SCHEMA.md, the configuration and the migration carry the same sentence, and a test inserts a request with neither person to keep the operator from coming back.
- Request status travels as the schema's word, `pending_approval`, not as the camelCase of the enum name. The underscore exists in the table and in the contract and nowhere in C#, so the six words moved to one place in the domain that the database conversion, the response and the error messages all read. A second list would have drifted on the seventh state.
- The browser suite clears its own rows before it runs. The development database had accumulated 536 positions and 501 units across runs, and a chart test that draws the whole company began failing because the response is capped at five hundred: a test that passed last week broke for a reason nobody could see in the diff. `scripts/reset-dev-data.sql` deletes the business rows the suite creates and keeps users, roles, catalogues and settings, which are what it signs in with.
- The folio a person reads is the end of the identifier, not the beginning. UUIDv7 starts with a timestamp, so two records created in the same minute showed the same eight characters in the list — the defect was visible the first time two vacancies appeared side by side. The last characters are the random ones, and one helper now produces the folio everywhere instead of eight slices in eight files.
- The vacancy detail reads the tenant's currency before opening its own transaction. The settings store opens one of its own, and one DbContext cannot run two: the browser test found it as a page that never loaded, which is how a nested transaction should look from outside.
- The work email became unique per tenant. It is the only bridge the schema has between an account and an employee, and ORG-09 and the approval chain both walk it; two employees sharing one are two people the rule cannot tell apart, and the query would have picked whichever row came first. The duplicate now answers `EMAIL_ALREADY_EXISTS` on `workEmail` instead of an `EMPLOYEE_NUMBER_TAKEN` that named the wrong field, which is how the defect surfaced.
- Submitting does two jobs with one name: it sends a draft and it reopens a rejected request in the next round. The alternative was a second route for resubmission, which would have put the same transition behind two paths and two guards to keep in step. The domain decides which of the two it is from the state, so a caller cannot pick.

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
- A password reset revokes the refresh chain but not an access token already issued, which stays valid until it expires: the documented trade of a stateless bearer (SECURITY.md G2). Closing it needs a token version per account and a check in the guard, and it is not in the contract today.
- `must_change_password` is set by creation and by reset, but no operation changes the password: the contract has no change-password route. The flag is honoured by nothing yet.

### Verified

| Date | What | By whom | Evidence |
| :--- | :--- | :--- | :--- |
| 2026-11-25 | Sign-in, the error state with its code and correlation id, and the shell with the administrator's rail | The product owner, in a browser, against the container stack | Signed in at `https://localhost` with the provisioned administrator; the shell showed the five areas plus Administración |
| 2026-11-25 | HTTPS by the machine's LAN address, with a valid chain and the host allowlist still rejecting a foreign name | Automated, from the host and from a separate network stack | `https://10.1.12.129/api/v1/health/live` answered 200 with `ssl_verify_result=0`; `Host: otro.example` answered 400 |
| 2026-12-02 | NFR-1.7, the org chart renders within 800 ms with 500 positions | Automated, in a browser, median of 5 renders per mode | Fixture of 500 positions, 400 holders and 501 units: table 7 ms, tree 5 ms, graph 6 ms; the worst single render was 40 ms |

The `0.0.1` gate asks for a host that is not the development machine. That is verified in two
halves: the certificate carries the LAN IP in its subject alternative names, and a request from
a separate network namespace reaches it with a valid chain. The remaining half — a physical
device on the same network — needs an inbound rule for 443, which on a domain-joined machine is
an administrator's decision:

```
New-NetFirewallRule -DisplayName "Cantera HTTPS (dev)" -Direction Inbound -Protocol TCP -LocalPort 443 -Action Allow -Profile Domain,Private
```

`cantera.local` is **out of scope for now**: it needs a hosts entry or a DNS record on every
machine that visits it, and the LAN address plus a certificate that carries it is enough to
prove the product serves over HTTPS from outside the loopback.
