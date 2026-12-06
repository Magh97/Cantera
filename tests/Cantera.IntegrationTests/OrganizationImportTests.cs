using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Cantera.Domain.Org;
using ClosedXML.Excel;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-004. One workbook per organization. The preview counts without writing, the apply writes
/// units, positions and employees with their parents and leads, and a file with one bad row leaves
/// the organization untouched.
/// </summary>
public sealed class OrganizationImportTests : IClassFixture<PostgresFixture>
{
    private const string Password = "Cantera.2026!";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PostgresFixture _fixture;

    public OrganizationImportTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task The_preview_writes_nothing_and_the_apply_fills_the_organization()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var organization = await CreateOrganizationAsync($"import-{suffix}");

        var workbook = Workbook(
            ($"dir-{suffix}", "Dirección", "direction", null, $"e1-{suffix}"),
            ($"ops-{suffix}", "Operaciones", "management", $"dir-{suffix}", null),
            ($"tech-{suffix}", "Tecnología", "department", $"ops-{suffix}", null));

        var preview = await ImportAsync(client, organization.Id, workbook, preview: true);
        Assert.False(preview.Applied);
        Assert.True(preview.Preview);
        Assert.Equal(0, preview.Rejected);
        Assert.Equal(9, preview.Created);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
            Assert.False(await db.OrgUnits.AnyAsync(unit => unit.Code == $"dir-{suffix}"));
            Assert.False(await db.ProcessEvents.AnyAsync(processEvent => processEvent.EntityId == organization.Id));
            await transaction.CommitAsync();
        }

        var applied = await ImportAsync(client, organization.Id, workbook, preview: false);
        Assert.True(applied.Applied);
        Assert.Equal(0, applied.Rejected);
        Assert.Equal(9, applied.Created);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

            var units = await db.OrgUnits
                .Where(unit => unit.Code == $"dir-{suffix}" || unit.Code == $"ops-{suffix}" || unit.Code == $"tech-{suffix}")
                .ToListAsync();

            Assert.Equal(3, units.Count);
            Assert.All(units, unit => Assert.Equal(organization.Id, unit.OrganizationId));
            Assert.Equal(units.Single(unit => unit.Code == $"dir-{suffix}").Id,
                units.Single(unit => unit.Code == $"ops-{suffix}").ParentId);

            var positions = await db.Positions
                .Where(position => position.Code == $"dir-pos-{suffix}"
                    || position.Code == $"dev-{suffix}"
                    || position.Code == $"sr-{suffix}")
                .ToListAsync();

            Assert.Equal(3, positions.Count);
            Assert.False(positions.Single(position => position.Code == $"dir-pos-{suffix}").SingleHeadcount);

            var employees = await db.Employees
                .Where(employee => employee.EmployeeNumber == $"e1-{suffix}"
                    || employee.EmployeeNumber == $"e2-{suffix}"
                    || employee.EmployeeNumber == $"e3-{suffix}")
                .ToListAsync();

            Assert.Equal(3, employees.Count);
            Assert.Equal(employees.Single(employee => employee.EmployeeNumber == $"e2-{suffix}").Id,
                employees.Single(employee => employee.EmployeeNumber == $"e3-{suffix}").ManagerId);

            var direction = units.Single(unit => unit.Code == $"dir-{suffix}");
            Assert.Equal(employees.Single(employee => employee.EmployeeNumber == $"e1-{suffix}").Id, direction.ManagerEmployeeId);

            var imported = await db.ProcessEvents.SingleAsync(processEvent =>
                processEvent.Entity == "organization"
                && processEvent.EntityId == organization.Id
                && processEvent.Action == "imported");

            Assert.Equal(organization.Id, imported.OrganizationId);
            Assert.Equal("imported", imported.Action);
            using var data = JsonDocument.Parse(imported.Data!);
            Assert.Equal(9, data.RootElement.GetProperty("created").GetInt32());
            Assert.Equal(0, data.RootElement.GetProperty("updated").GetInt32());

            await transaction.CommitAsync();
        }
    }

    [Fact]
    public async Task An_access_row_invites_a_new_account_and_the_link_sets_its_password()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var organization = await CreateOrganizationAsync($"import-access-{suffix}");
        var email = $"invite-{suffix}@login.test";

        var workbook = WorkbookWithAccess(
            [
                ($"dir-{suffix}", "Dirección", "direction", null, null),
                ($"ops-{suffix}", "Operaciones", "management", $"dir-{suffix}", null),
                ($"tech-{suffix}", "Tecnología", "department", $"ops-{suffix}", null),
            ],
            email);

        var result = await ImportAsync(client, organization.Id, workbook, preview: false);

        Assert.True(result.Applied);
        Assert.Equal(1, result.Invited);

        var invitation = result.Rows.Single(row => row.Status == "invited");
        var token = QueryHelpers.ParseQuery(new Uri(invitation.Detail!).Query)["token"].ToString();
        Assert.False(string.IsNullOrWhiteSpace(token));

        var accepted = await client.PostAsJsonAsync(
            "/api/v1/auth/invitations/accept",
            new { token, password = "Cantera.2026!" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password = "Cantera.2026!" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task One_bad_row_leaves_the_whole_import_unapplied()
    {
        using var factory = new CanteraApiFactory(_fixture);
        using var client = await SignedInAsync(factory, PostgresFixture.LoginEmail);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var organization = await CreateOrganizationAsync($"import-bad-{suffix}");

        var workbook = Workbook(
            ($"dir-{suffix}", "Dirección", "direction", null, null),
            ($"tech-{suffix}", "Tecnología", "department", $"missing-{suffix}", null));

        var result = await ImportAsync(client, organization.Id, workbook, preview: false);

        Assert.False(result.Applied);
        Assert.True(result.Rejected > 0);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        Assert.False(await db.OrgUnits.AnyAsync(unit => unit.Code == $"dir-{suffix}"));
        await transaction.CommitAsync();
    }

    private async Task<Organization> CreateOrganizationAsync(string code)
    {
        var organization = new Organization
        {
            TenantId = _fixture.Login.Id,
            Code = code,
            Name = code,
            LegalName = $"{code}, S.A. de C.V.",
            Kind = OrganizationKinds.Client,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return organization;
    }

    private static byte[] Workbook(params (string Code, string Name, string Kind, string? Parent, string? Manager)[] units) =>
        BuildWorkbook(units, accessEmail: null);

    private static byte[] WorkbookWithAccess(
        (string Code, string Name, string Kind, string? Parent, string? Manager)[] units,
        string accessEmail) =>
        BuildWorkbook(units, accessEmail);

    private static byte[] BuildWorkbook(
        (string Code, string Name, string Kind, string? Parent, string? Manager)[] units,
        string? accessEmail)
    {
        using var workbook = new XLWorkbook();
        var unitSheet = workbook.AddWorksheet("Unidades");
        var headers = new[] { "codigo", "nombre", "tipo", "codigo_padre", "encargado_num_empleado", "activo" };

        for (var column = 0; column < headers.Length; column++)
        {
            unitSheet.Cell(1, column + 1).Value = headers[column];
        }

        for (var row = 0; row < units.Length; row++)
        {
            var (code, name, kind, parent, manager) = units[row];
            unitSheet.Cell(row + 2, 1).Value = code;
            unitSheet.Cell(row + 2, 2).Value = name;
            unitSheet.Cell(row + 2, 3).Value = kind;
            unitSheet.Cell(row + 2, 4).Value = parent ?? string.Empty;
            unitSheet.Cell(row + 2, 5).Value = manager ?? string.Empty;
            unitSheet.Cell(row + 2, 6).Value = true;
        }

        var suffix = units[0].Code.Split('-').Last();
        var positionSheet = workbook.AddWorksheet("Puestos");
        var positionHeaders = new[] { "codigo", "titulo", "unidad_codigo", "puesto_padre_codigo", "headcount" };
        for (var column = 0; column < positionHeaders.Length; column++)
        {
            positionSheet.Cell(1, column + 1).Value = positionHeaders[column];
        }

        var directionCode = units.Single(unit => unit.Code.StartsWith("dir-", StringComparison.Ordinal)).Code;
        var techCode = units.Single(unit => unit.Code.StartsWith("tech-", StringComparison.Ordinal)).Code;

        positionSheet.Cell(2, 1).Value = $"dir-pos-{suffix}";
        positionSheet.Cell(2, 2).Value = "Dirección";
        positionSheet.Cell(2, 3).Value = directionCode;
        positionSheet.Cell(2, 5).Value = 2;

        positionSheet.Cell(3, 1).Value = $"dev-{suffix}";
        positionSheet.Cell(3, 2).Value = "Desarrollador";
        positionSheet.Cell(3, 3).Value = techCode;
        positionSheet.Cell(3, 5).Value = 2;

        positionSheet.Cell(4, 1).Value = $"sr-{suffix}";
        positionSheet.Cell(4, 2).Value = "Desarrollador senior";
        positionSheet.Cell(4, 3).Value = techCode;
        positionSheet.Cell(4, 4).Value = $"dev-{suffix}";
        positionSheet.Cell(4, 5).Value = 1;

        var employeeSheet = workbook.AddWorksheet("Empleados");
        var employeeHeaders = new[] { "num_empleado", "nombre", "correo", "puesto_codigo", "jefe_num_empleado", "fecha_alta", "activo" };
        for (var column = 0; column < employeeHeaders.Length; column++)
        {
            employeeSheet.Cell(1, column + 1).Value = employeeHeaders[column];
        }

        employeeSheet.Cell(2, 1).Value = $"e1-{suffix}";
        employeeSheet.Cell(2, 2).Value = "Elena Directora";
        employeeSheet.Cell(2, 4).Value = $"dir-pos-{suffix}";
        employeeSheet.Cell(2, 6).Value = "2024-01-10";
        employeeSheet.Cell(2, 7).Value = true;

        employeeSheet.Cell(3, 1).Value = $"e2-{suffix}";
        employeeSheet.Cell(3, 2).Value = "Diego Desarrollador";
        employeeSheet.Cell(3, 4).Value = $"dev-{suffix}";
        employeeSheet.Cell(3, 6).Value = "2024-02-01";
        employeeSheet.Cell(3, 7).Value = true;

        employeeSheet.Cell(4, 1).Value = $"e3-{suffix}";
        employeeSheet.Cell(4, 2).Value = "Sara Senior";
        employeeSheet.Cell(4, 4).Value = $"sr-{suffix}";
        employeeSheet.Cell(4, 5).Value = $"e2-{suffix}";
        employeeSheet.Cell(4, 6).Value = "2024-03-01";
        employeeSheet.Cell(4, 7).Value = true;

        if (accessEmail is not null)
        {
            var accessSheet = workbook.AddWorksheet("Accesos");
            var accessHeaders = new[] { "correo", "rol", "unidad_codigo", "activo" };
            for (var column = 0; column < accessHeaders.Length; column++)
            {
                accessSheet.Cell(1, column + 1).Value = accessHeaders[column];
            }

            accessSheet.Cell(2, 1).Value = accessEmail;
            accessSheet.Cell(2, 2).Value = "requester";
            accessSheet.Cell(2, 3).Value = directionCode;
            accessSheet.Cell(2, 4).Value = true;
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static async Task<ImportBody> ImportAsync(
        HttpClient client, Guid organizationId, byte[] workbook, bool preview)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(workbook);
        file.Headers.ContentType = new MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(file, "file", "organization.xlsx");

        var response = await client.PostAsync(
            $"/api/v1/organizations/{organizationId}/import?preview={preview.ToString().ToLowerInvariant()}",
            form,
            CancellationToken.None);

        var payload = await response.Content.ReadAsStringAsync(CancellationToken.None);
        Assert.True(response.StatusCode == HttpStatusCode.OK, payload);
        return JsonSerializer.Deserialize<ImportBody>(payload, Json)!;
    }

    private static async Task<HttpClient> SignedInAsync(CanteraApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email, password = Password }, CancellationToken.None);

        var body = await response.Content.ReadFromJsonAsync<TokenBody>(Json, CancellationToken.None);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private sealed record ImportBody(
        bool Preview,
        bool Applied,
        int Created,
        int Updated,
        int Invited,
        int Rejected,
        IReadOnlyList<ImportRowBody> Rows);

    private sealed record ImportRowBody(
        int Line,
        string Sheet,
        string Key,
        string Status,
        string? Code,
        string? Message,
        string? Detail);

    private sealed record TokenBody(string AccessToken);
}
