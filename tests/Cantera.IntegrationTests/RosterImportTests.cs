using Cantera.Domain.Iam;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-014. The criterion is the one that matters: a file with an incomplete header is rejected
/// and creates no rows. The rest of the file proves the import is usable — a preview that does
/// not write, a row that fails alone, and a second import that updates instead of duplicating.
/// </summary>
public sealed class RosterImportTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private readonly PostgresFixture _fixture;

    public RosterImportTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_header_missing_a_column_rejects_the_file_and_creates_nothing()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var code = $"HDR{Guid.NewGuid():N}"[..8];
        await PositionAsync(client, code);

        var before = await CountAsync(client);

        // "fecha_ingreso" is missing on purpose.
        var response = await ImportAsync(client, $"""
            numero_empleado;nombre_completo;puesto
            HDR-1;Persona Uno;{code}-P
            HDR-2;Persona Dos;{code}-P
            """);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ErrorBody>(CancellationToken.None);
        Assert.Equal("CSV_HEADER_INVALID", body!.Code);
        Assert.Contains("fecha_ingreso", body.Message, StringComparison.Ordinal);

        Assert.Equal(before, await CountAsync(client));
    }

    [Fact]
    public async Task A_preview_reports_the_rows_and_writes_nothing()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var code = $"PRV{Guid.NewGuid():N}"[..8];
        await PositionAsync(client, code);

        var before = await CountAsync(client);

        var preview = await ImportAsync(client, $"""
            numero_empleado;nombre_completo;correo_trabajo;puesto;fecha_ingreso
            {code}-1;Persona Uno;uno@acme.test;{code}-P;2024-01-15
            {code}-2;Persona Dos;dos@acme.test;{code}-P;15/02/2024
            """, preview: true);

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var result = await preview.Content.ReadFromJsonAsync<ImportBody>(CancellationToken.None);
        Assert.True(result!.Preview);
        Assert.Equal(2, result.Created);
        Assert.Equal(0, result.Rejected);

        Assert.Equal(before, await CountAsync(client));
    }

    [Fact]
    public async Task An_import_creates_the_rows_and_a_second_one_updates_them()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var code = $"IMP{Guid.NewGuid():N}"[..8];
        var position = await PositionAsync(client, code);

        var first = await ImportAsync(client, $"""
            numero_empleado;nombre_completo;correo_trabajo;puesto;fecha_ingreso
            {code}-1;Persona Uno;UNO@ACME.TEST;{code}-P;2024-01-15
            """);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<ImportBody>(CancellationToken.None);
        Assert.Equal(1, created!.Created);
        Assert.Equal("created", Assert.Single(created.Rows).Status);

        var imported = await FindByNumberAsync(client, $"{code}-1");
        Assert.NotNull(imported);
        Assert.Equal("uno@acme.test", imported.WorkEmail);
        Assert.Equal(position, imported.PositionId);

        var second = await ImportAsync(client, $"""
            numero_empleado;nombre_completo;correo_trabajo;puesto;fecha_ingreso
            {code}-1;Persona Uno Corregida;uno@acme.test;{code}-P;2024-01-15
            """);

        var updated = await second.Content.ReadFromJsonAsync<ImportBody>(CancellationToken.None);
        Assert.Equal(0, updated!.Created);
        Assert.Equal(1, updated.Updated);

        var after = await FindByNumberAsync(client, $"{code}-1");
        Assert.Equal("Persona Uno Corregida", after!.FullName);
    }

    [Fact]
    public async Task A_bad_row_is_reported_alone_and_the_others_are_imported()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await RecruiterClientAsync(factory);
        var code = $"ROW{Guid.NewGuid():N}"[..8];
        await PositionAsync(client, code);

        var response = await ImportAsync(client, $"""
            numero_empleado;nombre_completo;puesto;fecha_ingreso
            {code}-1;Bien;{code}-P;2024-01-15
            {code}-2;Puesto inexistente;NO-EXISTE;2024-01-15
            {code}-3;Sin fecha;{code}-P;no-es-fecha
            {code}-1;Repetido en el archivo;{code}-P;2024-01-15
            """);

        var result = await response.Content.ReadFromJsonAsync<ImportBody>(CancellationToken.None);

        Assert.Equal(1, result!.Created);
        Assert.Equal(3, result.Rejected);
        Assert.Equal(4, result.Rows.Count);
        Assert.Equal("created", result.Rows[0].Status);
        Assert.Equal("NOT_FOUND", result.Rows[1].Code);
        Assert.Equal("rejected", result.Rows[2].Status);
        Assert.Contains("twice", result.Rows[3].Message, StringComparison.OrdinalIgnoreCase);

        Assert.NotNull(await FindByNumberAsync(client, $"{code}-1"));
        Assert.Null(await FindByNumberAsync(client, $"{code}-2"));
    }

    private async Task<HttpClient> RecruiterClientAsync(CanteraApiFactory factory)
    {
        var email = $"csv-{Guid.NewGuid():N}"[..14] + "@login.test";
        await _fixture.CreateUserAsync(email, Password, RoleKeys.Recruiter);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenBody>(CancellationToken.None))!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<HttpResponseMessage> ImportAsync(HttpClient client, string csv, bool preview = false)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", "roster.csv");

        return await client.PostAsync($"/api/v1/employees/import?preview={preview}", content, CancellationToken.None);
    }

    private static async Task<Guid> PositionAsync(HttpClient client, string code)
    {
        var unit = await client.PostAsJsonAsync(
            "/api/v1/org-units", new { code = $"{code}-U", name = $"Unidad {code}" }, CancellationToken.None);
        unit.EnsureSuccessStatusCode();
        var unitId = (await unit.Content.ReadFromJsonAsync<UnitBody>(CancellationToken.None))!.Id;

        var position = await client.PostAsJsonAsync(
            "/api/v1/positions",
            new { code = $"{code}-P", title = $"Puesto {code}", unitId, singleHeadcount = false },
            CancellationToken.None);
        position.EnsureSuccessStatusCode();

        return (await position.Content.ReadFromJsonAsync<PositionBody>(CancellationToken.None))!.Id;
    }

    private static async Task<int> CountAsync(HttpClient client)
    {
        var roster = await client.GetFromJsonAsync<List<EmployeeBody>>("/api/v1/employees", CancellationToken.None);
        return roster!.Count;
    }

    private static async Task<EmployeeBody?> FindByNumberAsync(HttpClient client, string number)
    {
        var roster = await client.GetFromJsonAsync<List<EmployeeBody>>(
            $"/api/v1/employees?status=active", CancellationToken.None);

        return roster!.SingleOrDefault(employee => employee.EmployeeNumber == number);
    }

    private sealed record ImportBody(bool Preview, int Created, int Updated, int Rejected, List<RowBody> Rows);

    private sealed record RowBody(int Line, string EmployeeNumber, string Status, string? Code, string? Message);

    private sealed record UnitBody(Guid Id);

    private sealed record PositionBody(Guid Id);

    private sealed record EmployeeBody(Guid Id, string EmployeeNumber, string FullName, string? WorkEmail, Guid PositionId);

    private sealed record TokenBody(string AccessToken);

    private sealed record ErrorBody(string Code, string Message, string? Field, string CorrelationId);
}
