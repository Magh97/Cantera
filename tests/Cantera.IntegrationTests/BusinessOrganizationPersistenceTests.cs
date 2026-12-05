using Cantera.Domain.Org;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// V2-001. The organization is the business entity inside the tenant. Two organizations of the
/// same tenant are distinct rows; an organization of another tenant is invisible even when the
/// query has no filter. The parent link is preserved and the kind is constrained.
/// </summary>
public sealed class BusinessOrganizationPersistenceTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public BusinessOrganizationPersistenceTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Organizations_belong_to_one_tenant_and_keep_their_parent()
    {
        var acmeInternal = NewOrganization(_fixture.Acme.Id, "acme-internal", OrganizationKinds.Internal);
        var acmeClient = NewOrganization(_fixture.Acme.Id, "acme-client", OrganizationKinds.Client);
        acmeClient.ParentOrganizationId = acmeInternal.Id;
        var globexInternal = NewOrganization(_fixture.Globex.Id, "globex-internal", OrganizationKinds.Internal);

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
            db.Organizations.AddRange(acmeInternal, acmeClient);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Globex.Id);
            db.Organizations.Add(globexInternal);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Acme.Id);
            var rows = await db.Organizations.AsNoTracking().OrderBy(row => row.Code).ToListAsync();

            Assert.Equal(2, rows.Count);
            Assert.Equal(["acme-client", "acme-internal"], rows.Select(row => row.Code));
            Assert.Equal(acmeInternal.Id, rows.Single(row => row.Code == "acme-client").ParentOrganizationId);
            await transaction.CommitAsync();
        }

        await using (var db = _fixture.CreateContext())
        {
            await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Globex.Id);
            var rows = await db.Organizations.AsNoTracking().ToListAsync();

            Assert.Single(rows);
            Assert.Equal("globex-internal", rows[0].Code);
            await transaction.CommitAsync();
        }
    }

    [Fact]
    public async Task A_kind_outside_the_two_values_is_refused_by_the_database()
    {
        var invalid = NewOrganization(_fixture.Reports.Id, "bad-kind", "partner");

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Reports.Id);
        db.Organizations.Add(invalid);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        await transaction.RollbackAsync();
    }

    private static Organization NewOrganization(Guid tenantId, string code, string kind) => new()
    {
        TenantId = tenantId,
        Code = code,
        Name = code,
        LegalName = $"{code}, S.A. de C.V.",
        Kind = kind,
        CreatedAt = DateTimeOffset.UtcNow,
    };
}
