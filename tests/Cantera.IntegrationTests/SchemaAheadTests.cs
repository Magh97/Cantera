using Npgsql;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-126 and SYS-04. A binary older than the database must refuse to start: the history carries a
/// migration the build does not know, and serving would mean modelling columns that are not there.
/// The fake row is removed in a finally so the rest of the suite keeps a schema it understands.
/// </summary>
public sealed class SchemaAheadTests : IClassFixture<PostgresFixture>
{
    private const string Future = "99999999999999_Future";

    private readonly PostgresFixture _fixture;

    public SchemaAheadTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_database_ahead_refuses_to_start_with_schema_ahead()
    {
        await ExecuteAsync(
            """insert into "__EFMigrationsHistory" ("MigrationId", "ProductVersion") values (@id, '10.0.0')""",
            Future);

        try
        {
            using var factory = new CanteraApiFactory(_fixture);

            var failure = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

            Assert.Contains("SCHEMA_AHEAD", failure.ToString(), StringComparison.Ordinal);
            Assert.Contains(Future, failure.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            await ExecuteAsync(
                """delete from "__EFMigrationsHistory" where "MigrationId" = @id""",
                Future);
        }
    }

    private async Task ExecuteAsync(string sql, string id)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync();
    }
}
