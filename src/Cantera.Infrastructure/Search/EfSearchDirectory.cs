using Cantera.Application.Abstractions;
using Cantera.Application.Search;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cantera.Infrastructure.Search;

/// <summary>
/// The three families the topbar reaches: candidates by name or email, vacancies by position or
/// unit, employees by name, number or work email. Row-level security applies because every read
/// runs inside the tenant transaction the guard opened.
/// </summary>
public sealed class EfSearchDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : ISearchDirectory
{
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(
        string term, int perGroup, CancellationToken cancellationToken)
    {
        var pattern = $"%{term}%";

        await using var transaction = await db.BeginTenantTransactionAsync(
            currentTenant.TenantId ?? throw new InvalidOperationException("Search needs a bound tenant."),
            cancellationToken);

        var requests = await (
                from request in db.HeadcountRequests.AsNoTracking()
                join position in db.Positions.AsNoTracking() on request.PositionId equals position.Id
                where EF.Functions.ILike(CanteraDbFunctions.Unaccent(request.Folio), CanteraDbFunctions.Unaccent(pattern))
                orderby request.CreatedAt descending
                select new SearchHit("request", request.Id, request.Folio, position.Title))
            .Take(perGroup)
            .ToListAsync(cancellationToken);

        var candidates = await db.Candidates.AsNoTracking()
            .Where(candidate => candidate.AnonymizedAt == null
                && (EF.Functions.ILike(CanteraDbFunctions.Unaccent(candidate.FullName), CanteraDbFunctions.Unaccent(pattern))
                    || EF.Functions.ILike(CanteraDbFunctions.Unaccent(candidate.Email), CanteraDbFunctions.Unaccent(pattern))))
            .OrderByDescending(candidate => candidate.LastActivityAt)
            .Take(perGroup)
            .Select(candidate => new SearchHit("candidate", candidate.Id, candidate.FullName, candidate.Email))
            .ToListAsync(cancellationToken);

        var vacancies = await (
                from vacancy in db.Vacancies.AsNoTracking()
                join position in db.Positions.AsNoTracking() on vacancy.PositionId equals position.Id
                join unit in db.OrgUnits.AsNoTracking() on vacancy.UnitId equals unit.Id
                where EF.Functions.ILike(CanteraDbFunctions.Unaccent(position.Title), CanteraDbFunctions.Unaccent(pattern))
                    || EF.Functions.ILike(CanteraDbFunctions.Unaccent(unit.Name), CanteraDbFunctions.Unaccent(pattern))
                    || EF.Functions.ILike(CanteraDbFunctions.Unaccent(vacancy.Folio), CanteraDbFunctions.Unaccent(pattern))
                orderby vacancy.CreatedAt descending
                select new SearchHit("vacancy", vacancy.Id, position.Title, vacancy.Folio + " · " + unit.Name))
            .Take(perGroup)
            .ToListAsync(cancellationToken);

        var employees = await (
                from employee in db.Employees.AsNoTracking()
                join position in db.Positions.AsNoTracking() on employee.PositionId equals position.Id
                where employee.Status == EmployeeStatus.Active
                    && (EF.Functions.ILike(CanteraDbFunctions.Unaccent(employee.FullName), CanteraDbFunctions.Unaccent(pattern))
                        || EF.Functions.ILike(employee.EmployeeNumber, pattern)
                        || (employee.WorkEmail != null
                            && EF.Functions.ILike(CanteraDbFunctions.Unaccent(employee.WorkEmail), CanteraDbFunctions.Unaccent(pattern))))
                orderby employee.FullName
                select new SearchHit("employee", employee.Id, employee.FullName, position.Title))
            .Take(perGroup)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return [.. requests, .. candidates, .. vacancies, .. employees];
    }
}
