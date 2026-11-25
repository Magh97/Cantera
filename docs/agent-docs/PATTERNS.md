# PATTERNS

How to add the four things you will add.

## 1. An endpoint
```
1. Open docs/api/openapi.yaml and declare the operation.
2. Create Application/<Module>/<Verb><Noun>.cs
   - record <Verb><Noun>Command(...)   or Query(...)
   - sealed handler with HandleAsync
   - FluentValidation validator
3. Declare the route in Api/Endpoints/<Module>Endpoints.cs
   - .RequireRoles(...)  (an endpoint without a role fails the inventory test)
   - response type from the contract
4. Write an integration test that asserts the declared status codes.
5. Run the contract tests: a missing operation fails the build.
```
Handler skeleton:
```
public sealed class ApproveRequest(IRequestApprovals approvals, ICurrentUser user, IAuditWriter audit)
{
    public Task<RequestDto> HandleAsync(ApproveRequestCommand cmd, CancellationToken ct)
    {
        // load through the port, check state machine, mutate, audit inside the transaction
    }
}
```
A handler takes the typed ports its use case needs, never `DbContext`: `Application` does not
reference EF Core (ARCHITECTURE.md section 4). A port with the three methods this case uses is
smaller than the abstraction that would let it reach every table, and it is not the generic
`IRepository<T>` SCAFFOLD.md rejects, because it only has a door for what the case needs.

## 2. A migration
```
1. Add the entity to Domain and the DbSet to CanteraDbContext.
2. Add the EF configuration (table, columns, checks, indexes, policy).
3. dotnet ef migrations add <Name> -p src/Cantera.Infrastructure -s src/Cantera.Api
4. In the migration, add the RLS policy:
   alter table x enable row level security;
   create policy tenant_isolation on x
     using (tenant_id = current_setting('app.tenant_id')::uuid)
     with check (tenant_id = current_setting('app.tenant_id')::uuid);
5. Add the table to the isolation test fixture.
6. Migration is additive and reversible; never edit a shipped migration.
7. Rebuild before running the tests. `migrations add` rewrites the model snapshot but the test assemblies still hold the previous one, and `Database.Migrate` refuses to run with `PendingModelChangesWarning`.
```

## 3. A screen
```
1. Find the screen in docs/UI.md and read its four states.
2. Use only tokens from docs/DESIGN-SYSTEM.md; no raw hex, no new radius.
3. Compose from web/src/components (the twelve base components).
4. Loading is a skeleton shaped like the content.
5. Empty state names the object and the next action.
6. Error shows the API code and the correlation ID.
7. Keyboard: every action reachable; focus moves to the first invalid field.
8. Add the screen to the axe run.
```

## 4. A business rule
```
1. Add RN-NN to docs/SPEC.md: condition -> action.
2. Add or extend the requirement's acceptance criterion.
3. Implement in Domain, not in the endpoint.
4. One unit test for the illegal case, one for the legal case.
5. If an endpoint changes, update the contract and TRACEABILITY.
```

## Conventions
| Item | Convention |
|------|------------|
| Async | `HandleAsync`, `CancellationToken` last |
| Naming | No `I` prefix on handlers; `I` only on ports |
| Errors | Throw a typed `DomainException(code)`; middleware maps it |
| Time | Inject `IClock`, never `DateTime.UtcNow` in domain |
| Money | `decimal`, never `double` |
| Tests | Arrange with a builder, not SQL strings |
| One assertion | A test names the rule it proves |
