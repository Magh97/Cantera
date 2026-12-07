using Cantera.Application.Abstractions;
using Cantera.Application.Contracts;
using Cantera.Domain.Common;
using Cantera.Domain.Contracts;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Contracts;

/// <summary>
/// V2-069. The tenant's contract templates. The write and its audit share one transaction, and the
/// unique name is answered as a field validation instead of a primary-key error.
/// </summary>
public sealed class EfContractTemplateDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock) : IContractTemplateDirectory
{
    public async Task<IReadOnlyList<ContractTemplateView>> ListAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await db.ContractTemplates.AsNoTracking()
            .OrderBy(template => template.Name)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows.Select(ToView).ToList();
    }

    public async Task<ContractTemplateView> CreateAsync(
        string? name, string? contractType, string? body, Guid actorId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var template = new ContractTemplate
        {
            TenantId = TenantId(),
            ContractType = ContractTemplateHandlers.ParseType(contractType),
            CreatedBy = actorId,
            CreatedAt = now,
            UpdatedAt = now,
        };

        template.Rename(name ?? string.Empty);
        template.Rewrite(body ?? string.Empty);

        db.ContractTemplates.Add(template);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure)
            when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.Conflict, "That contract template name already exists in this tenant.", field: "name");
        }

        await audit.WriteAsync(
            entity: "contract_template",
            entityId: template.Id,
            action: "create",
            before: null,
            after: new { name = template.Name, contractType = ContractTemplateHandlers.WordOf(template.ContractType) },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(template);
    }

    public async Task<ContractTemplateView> UpdateAsync(
        Guid id,
        string? name,
        string? contractType,
        string? body,
        bool active,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var template = await db.ContractTemplates
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The contract template does not exist.");

        var before = new
        {
            name = template.Name,
            contractType = ContractTemplateHandlers.WordOf(template.ContractType),
            active = template.Active,
        };

        template.Rename(name ?? string.Empty);
        template.Rewrite(body ?? string.Empty);
        template.ContractType = ContractTemplateHandlers.ParseType(contractType);
        template.Active = active;
        template.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure)
            when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.Conflict, "That contract template name already exists in this tenant.", field: "name");
        }

        await audit.WriteAsync(
            entity: "contract_template",
            entityId: template.Id,
            action: "update",
            before: before,
            after: new { name = template.Name, contractType = ContractTemplateHandlers.WordOf(template.ContractType), active },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ToView(template);
    }

    private static ContractTemplateView ToView(ContractTemplate template) => new(
        template.Id,
        template.Name,
        ContractTemplateHandlers.WordOf(template.ContractType),
        template.Body,
        template.Active,
        template.UpdatedAt);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A contract template lives inside a tenant; none is bound.");
}
