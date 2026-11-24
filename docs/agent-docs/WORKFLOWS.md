# WORKFLOWS

The loops you run, in order, with the command that proves each one.

## Daily development
```
1. Pick the next task in docs/TASKS.md whose Depende de is done.
2. Read the requirement's acceptance criterion and the rule in docs/SPEC.md.
3. If the task adds an endpoint, declare it in docs/api/openapi.yaml first.
4. Implement: Domain -> Application -> Infrastructure -> Api -> web.
5. Test at the layer the rule lives in (see below).
6. Update docs if the implementation revealed a gap.
7. Commit: feat(<module>): <what changed>
```

## Test loop
| Layer | Command | Proves |
|-------|---------|--------|
| Unit | `dotnet test tests/Cantera.UnitTests` | State machine, condition evaluator, validators |
| Integration | `dotnet test tests/Cantera.IntegrationTests` | Migrations, RLS, constraints, triggers |
| Contract | `dotnet test tests/Cantera.ContractTests` | Every declared operation answers its status codes |
| E2E | `npm --prefix web run test:e2e` | The five flows, plus axe |
| Docs | `python .agents/skills/docs-pipeline/scripts/run-all.py .` | The set stays complete and consistent |

## Adding a requirement
```
1. New ID in docs/REQUIREMENTS.md: priority, release, verifiable criterion.
2. Row in docs/TRACEABILITY.md with endpoint, table and test.
3. If it changes the design, an ADR with the rejected alternative.
4. Tasks in docs/TASKS.md, at most 8 h each.
5. Run the four gates; an untraced ID is a gate failure.
```

## Releasing a slice
```
1. All tasks of the slice done and their tests green.
2. docs/ROADMAP.md definition of done, all five criteria.
3. Deploy on a host that is not the development machine.
4. Walk the flow with a real user; write what surprised you.
5. Update the coverage table and the calibration note in docs/TASKS.md.
6. Tag: 0.x.y. Public tag of a theme is its last slice.
```

## Incident
```
1. Ask for the correlationId from the screen or the email.
2. Query the audit log by correlationId and date.
3. Check /health/ready, licence expiry and host clock.
4. Follow the playbook in docs/OPERATIONS.md section 6.
5. If data was exposed, the client notifies; we provide the record list.
```

## Anti-patterns in this repository
| Don't | Do |
|-------|-----|
| Add a table without a policy | Migration includes RLS and the isolation fixture |
| Add a screen without its four states | Read UI.md first |
| Estimate points without hours | Hours first, then the bucket |
| Fix a gate by weakening the check | Fix the document, or document the false positive |
| Edit an accepted ADR | Write a new one that supersedes it |
