using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Cantera.Domain.Requests;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cantera.Infrastructure.Requests;

/// <summary>
/// The requests, inside the tenant the guard bound. The trigger is the authority on a replacement
/// naming somebody who left; this adapter turns its refusal into the code the contract declares,
/// so a race between reading the roster and writing the request still ends in a sentence the
/// screen can show.
/// </summary>
public sealed class EfRequestDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : IRequestDirectory
{
    public async Task<RequestView> AddAsync(HeadcountRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.HeadcountRequests.Add(request);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is PostgresException { ConstraintName: "headcount_request_replacement_terminated" })
        {
            throw new DomainException(
                ErrorCodes.ReplacementEmployeeRequired,
                "A replacement names an employee of this tenant who has left.",
                field: "replacesEmployeeId");
        }

        await transaction.CommitAsync(cancellationToken);
        return RequestView.From(request);
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A request is written inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}
