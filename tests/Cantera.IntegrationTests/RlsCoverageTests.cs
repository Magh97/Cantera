using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// The rule that stops table forty-five from being the leak: every table in the schema has
/// row-level security enabled **and forced**, and at least one policy. Adding a table without
/// its policy fails here, in the build, instead of failing in front of a client.
/// </summary>
public sealed class RlsCoverageTests : IClassFixture<PostgresFixture>
{
    private static readonly string[] ThisWave =
    [
        "org_unit", "position", "employee", "headcount_request", "request_approval", "notification_log",
        "vacancy", "vacancy_channel", "publication_record", "stored_file", "intake",
        "candidate", "candidate_consent", "candidate_event",
        "pipeline_stage", "application",
        "questionnaire", "questionnaire_question", "questionnaire_condition",
        "vacancy_questionnaire", "screening_decision",
        "rejection_reason", "stage_transition",
        "competency", "interview", "interview_panel", "interview_feedback", "interview_history",
        "offer", "contract", "hiring_document", "tenant_host", "oidc_login", "organization", "organization_membership", "user_invitation", "request_assignment",
    ];

    private readonly PostgresFixture _fixture;

    public RlsCoverageTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Every_table_in_the_schema_isolates_by_tenant()
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand("""
            select c.relname,
                   c.relrowsecurity,
                   c.relforcerowsecurity,
                   (select count(*) from pg_policies p
                     where p.schemaname = 'public' and p.tablename = c.relname)
              from pg_class c
              join pg_namespace n on n.oid = c.relnamespace
             where n.nspname = 'public'
               and c.relkind = 'r'
               and c.relname <> '__EFMigrationsHistory'
             order by c.relname
            """, connection);

        var tables = new List<(string Name, bool Enabled, bool Forced, long Policies)>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tables.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetInt64(3)));
            }
        }

        Assert.NotEmpty(tables);

        var unprotected = tables
            .Where(table => !table.Enabled || !table.Forced || table.Policies == 0)
            .Select(table => $"{table.Name} (enabled={table.Enabled}, forced={table.Forced}, policies={table.Policies})")
            .ToList();

        Assert.True(unprotected.Count == 0, $"Tables without isolation: {string.Join("; ", unprotected)}");
    }

    [Fact]
    public async Task The_tables_the_waves_added_are_in_the_inventory()
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "select count(*) from pg_tables where schemaname = 'public' and tablename = any(@names)", connection);
        command.Parameters.AddWithValue("names", ThisWave);

        Assert.Equal((long)ThisWave.Length, (long)(await command.ExecuteScalarAsync())!);
    }
}
