using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// S-10. The health and audit logs stay append-only for the application role even when it sets the
/// old session flags; only the role that owns the table, the one the platform deletion uses, can
/// remove rows.
/// </summary>
public sealed class HealthLogImmutabilityTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public HealthLogImmutabilityTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_application_role_cannot_delete_health_or_audit_logs_even_with_the_old_flags()
    {
        var tenantId = _fixture.Login.Id;
        var candidateId = Guid.NewGuid();
        var healthLogId = Guid.NewGuid();
        var auditId = Guid.NewGuid();

        await using (var connection = new NpgsqlConnection(_fixture.ApplicationConnectionString))
        {
            await connection.OpenAsync();
            await using var seed = await connection.BeginTransactionAsync();
            await using (var bind = new NpgsqlCommand(
                "select set_config('app.tenant_id', @tenant, true)", connection, seed))
            {
                bind.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
                await bind.ExecuteNonQueryAsync();
            }
            await using (var insert = new NpgsqlCommand("""
                insert into candidate (id, tenant_id, full_name, email)
                values (@candidate, @tenant, 'Log Probe', 'log-probe@example.test');
                insert into health_access_log (id, tenant_id, candidate_id, purpose, occurred_at)
                values (@log, @tenant, @candidate, 'probe', now());
                insert into audit_log (id, tenant_id, entity, action, correlation_id)
                values (@audit, @tenant, 'probe', 'insert', gen_random_uuid());
                """, connection, seed))
            {
                insert.Parameters.AddWithValue("candidate", candidateId);
                insert.Parameters.AddWithValue("tenant", tenantId);
                insert.Parameters.AddWithValue("log", healthLogId);
                insert.Parameters.AddWithValue("audit", auditId);
                await insert.ExecuteNonQueryAsync();
            }
            await seed.CommitAsync();
        }

        await using (var connection = new NpgsqlConnection(_fixture.ApplicationConnectionString))
        {
            await connection.OpenAsync();

            foreach (var attempt in new[]
            {
                (Table: "health_access_log", Id: healthLogId),
                (Table: "audit_log", Id: auditId),
            })
            {
                await using var transaction = await connection.BeginTransactionAsync();

                foreach (var setting in new[]
                {
                    $"select set_config('app.tenant_id', '{tenantId:D}', true)",
                    "select set_config('app.allow_health_delete', 'on', true)",
                    "select set_config('app.allow_audit_delete', 'on', true)",
                })
                {
                    await using var command = new NpgsqlCommand(setting, connection, transaction);
                    await command.ExecuteNonQueryAsync();
                }

                await using var delete = new NpgsqlCommand(
                    $"delete from {attempt.Table} where id = @id", connection, transaction);
                delete.Parameters.AddWithValue("id", attempt.Id);
                var failure = await Assert.ThrowsAsync<PostgresException>(
                    () => delete.ExecuteNonQueryAsync());
                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
                Assert.Contains("append-only", failure.MessageText, StringComparison.Ordinal);

                await transaction.RollbackAsync();
            }
        }

        await using (var owner = new NpgsqlConnection(_fixture.OwnerConnectionString))
        {
            await owner.OpenAsync();
            await using var transaction = await owner.BeginTransactionAsync();

            await using (var deleteHealth = new NpgsqlCommand(
                "delete from health_access_log where id = @id", owner, transaction))
            {
                deleteHealth.Parameters.AddWithValue("id", healthLogId);
                Assert.Equal(1, await deleteHealth.ExecuteNonQueryAsync());
            }

            await using (var deleteAudit = new NpgsqlCommand(
                "delete from audit_log where id = @id", owner, transaction))
            {
                deleteAudit.Parameters.AddWithValue("id", auditId);
                Assert.Equal(1, await deleteAudit.ExecuteNonQueryAsync());
            }

            await using (var deleteCandidate = new NpgsqlCommand(
                "delete from candidate where id = @id", owner, transaction))
            {
                deleteCandidate.Parameters.AddWithValue("id", candidateId);
                Assert.Equal(1, await deleteCandidate.ExecuteNonQueryAsync());
            }

            await transaction.CommitAsync();
        }
    }
}
