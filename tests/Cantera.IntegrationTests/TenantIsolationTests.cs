using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-004, the criterion of 0.0.1: two tenants in one database, and a session bound to
/// A reads zero rows of B even when the SQL carries no filter. The query is written
/// without a tenant filter on purpose: EF's global filter is a second line of defence,
/// not the one being proved here.
/// </summary>
public sealed class TenantIsolationTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public TenantIsolationTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_unfiltered_query_returns_only_the_rows_of_the_session_tenant()
    {
        var acmeRows = await QueryEmailsAsync(_fixture.Acme.Id);
        var globexRows = await QueryEmailsAsync(_fixture.Globex.Id);

        Assert.Equal(["ana@acme.test"], acmeRows);
        Assert.Equal(["beto@globex.test"], globexRows);
    }

    [Fact]
    public async Task A_session_without_a_tenant_reads_nothing_rather_than_everything()
    {
        await using var connection = new NpgsqlConnection(_fixture.ApplicationConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select count(*) from user_account", connection);

        var rows = (long)(await command.ExecuteScalarAsync())!;

        Assert.Equal(0, rows);
    }

    [Fact]
    public async Task A_session_cannot_write_a_row_for_another_tenant()
    {
        await using var connection = new NpgsqlConnection(_fixture.ApplicationConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, _fixture.Acme.Id);

        await using var command = new NpgsqlCommand("""
            insert into user_account (id, tenant_id, email, full_name, failed_attempts,
                                      must_change_password, active, created_at)
            values (gen_random_uuid(), @tenant, 'intruder@globex.test', 'Intruder', 0, false, true, now())
            """, connection, transaction);
        command.Parameters.AddWithValue("tenant", _fixture.Globex.Id);

        var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
    }

    private async Task<string[]> QueryEmailsAsync(Guid tenantId)
    {
        await using var connection = new NpgsqlConnection(_fixture.ApplicationConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, tenantId);

        await using var command = new NpgsqlCommand(
            "select email from user_account order by email", connection, transaction);

        var emails = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                emails.Add(reader.GetString(0));
            }
        }

        await transaction.RollbackAsync();
        return [.. emails];
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId)
    {
        await using var command = new NpgsqlCommand(
            "select set_config('app.tenant_id', @tenant, true)", connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
        await command.ExecuteNonQueryAsync();
    }
}
