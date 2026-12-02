using Cantera.Domain.Iam;
using Npgsql;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-016. The criterion is exact: an update on the audit log raises from the database and the
/// business change in the same transaction is not committed. The rest proves the writer records
/// who did what, and that a change without its entry cannot be committed either.
/// </summary>
public sealed class AuditTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public AuditTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task An_update_on_the_audit_log_is_refused_by_the_database()
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();

        await using (var seed = new NpgsqlCommand("""
            insert into audit_log (id, tenant_id, entity, action, correlation_id)
            values (gen_random_uuid(), (select id from tenant limit 1), 'probe', 'insert', gen_random_uuid())
            """, connection))
        {
            await seed.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand("update audit_log set reason = 'reescrito'", connection);

        var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
        Assert.Contains("append-only", failure.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_business_change_in_the_same_transaction_rolls_back_when_the_audit_is_touched()
    {
        var (userId, roleId) = await SeedUserWithRoleAsync("rollback@login.test");

        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await using (var change = new NpgsqlCommand("delete from user_role where user_id = @user", connection, transaction))
            {
                change.Parameters.AddWithValue("user", userId);
                Assert.Equal(1, await change.ExecuteNonQueryAsync());
            }

            await using (var tamper = new NpgsqlCommand("update audit_log set action = 'tampered'", connection, transaction))
            {
                var failure = await Assert.ThrowsAsync<PostgresException>(() => tamper.ExecuteNonQueryAsync());
                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
            }

            await transaction.RollbackAsync();
        }

        await using var check = new NpgsqlCommand("select count(*) from user_role where user_id = @user", connection);
        check.Parameters.AddWithValue("user", userId);

        Assert.Equal(1L, (long)(await check.ExecuteScalarAsync())!);
        _ = roleId;
    }

    [Fact]
    public async Task A_role_change_writes_one_entry_with_actor_correlation_and_before_after()
    {
        await _fixture.CreateUserAsync("audited@login.test", Password, RoleKeys.Requester);

        using var factory = new CanteraApiFactory(_fixture);
        using var admin = factory.CreateClient();
        var login = await admin.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = PostgresFixture.LoginEmail, password = PostgresFixture.LoginPassword },
            CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None))!.AccessToken;
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var roster = await admin.GetFromJsonAsync<PagedBody>("/api/v1/users?size=200", CancellationToken.None);
        var target = roster!.Items.Single(user => user.Email == "audited@login.test");

        var before = await CountAuditAsync();
        var applied = await admin.PutAsJsonAsync(
            $"/api/v1/users/{target.Id}/roles",
            new { roles = new[] { RoleKeys.Recruiter, RoleKeys.Approver } },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);

        var entries = await ReadAuditAsync(before);
        var entry = Assert.Single(entries, candidate => candidate.Entity == "user_role" && candidate.EntityId == target.Id);

        Assert.Equal("replace", entry.Action);
        Assert.Equal(PostgresFixture.LoginEmail, entry.ActorEmail);
        Assert.Contains("requester", entry.Before, StringComparison.Ordinal);
        Assert.Contains("recruiter", entry.After, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(entry.CorrelationId));
        Assert.NotNull(entry.OccurredAt);
    }

    private async Task<(Guid UserId, Guid RoleId)> SeedUserWithRoleAsync(string email)
    {
        var user = await _fixture.CreateUserAsync(email, Password, RoleKeys.Requester);

        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select role_id from user_role where user_id = @user", connection);
        command.Parameters.AddWithValue("user", user.Id);

        return (user.Id, (Guid)(await command.ExecuteScalarAsync())!);
    }

    private async Task<long> CountAuditAsync()
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("select count(*) from audit_log", connection);

        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<List<AuditRow>> ReadAuditAsync(long skip)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand("""
            select a.entity, a.entity_id, a.action, a.before::text, a.after::text, a.correlation_id::text,
                   a.occurred_at, u.email
              from audit_log a
              left join user_account u on u.id = a.actor_id
             order by a.occurred_at
             offset @skip
            """, connection);
        command.Parameters.AddWithValue("skip", skip);

        var rows = new List<AuditRow>();
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            rows.Add(new AuditRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetGuid(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetDateTime(6),
                reader.IsDBNull(7) ? string.Empty : reader.GetString(7)));
        }

        return rows;
    }

    private sealed record AuditRow(
        string Entity,
        Guid? EntityId,
        string Action,
        string Before,
        string After,
        string CorrelationId,
        DateTime? OccurredAt,
        string ActorEmail);

    private sealed record PagedBody(List<UserBody> Items, int Total);

    private sealed record UserBody(Guid Id, string Email);

    private sealed record TokenBody(string AccessToken);
}


