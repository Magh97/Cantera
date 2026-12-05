using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Templates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cantera.Infrastructure.Catalogs;

/// <summary>
/// Templates and their parts, inside the tenant the guard bound. A revision is one transaction:
/// retire and insert together, because two active versions of one name would make "the current
/// template" a question with two answers.
/// </summary>
public sealed class EfTemplateDirectory(CanteraDbContext db, ICurrentTenant currentTenant) : ITemplateDirectory
{
    public async Task<IReadOnlyList<TemplateView>> ListActiveAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var templates = await Query()
            .Where(template => template.Active)
            .OrderBy(template => template.Name)
            .ToListAsync(cancellationToken);

        var views = await ToViewsAsync(templates, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return views;
    }

    public async Task<TemplateView?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var template = await Query().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        var view = template is null ? null : (await ToViewsAsync([template], cancellationToken)).Single();

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<TemplateView> AddAsync(JobTemplate draft, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        db.JobTemplates.Add(draft);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A template with that name already exists. Edit it to produce a new version.",
                field: "name");
        }

        // The view is built before the commit on purpose: the tenant is bound for the length of
        // the transaction, and a read afterwards would answer with zero rows through the policy.
        var view = (await ToViewsAsync([draft], cancellationToken)).Single();

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<TemplateView> ReviseAsync(Guid retiredId, JobTemplate successor, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var current = await db.JobTemplates.SingleAsync(candidate => candidate.Id == retiredId, cancellationToken);
        current.Active = false;

        // The successor copies the resolved name and starts at version + 1; its parts were built
        // by the handler and cascade with it.
        db.JobTemplates.Add(successor);
        await db.SaveChangesAsync(cancellationToken);

        var view = (await ToViewsAsync([successor], cancellationToken)).Single();

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    public async Task<TemplateView> CloneAsync(Guid id, Guid? authorId, CancellationToken cancellationToken)
    {
        await using var transaction = await BeginAsync(cancellationToken);

        var source = await Query().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The template does not exist.");

        var successor = new JobTemplate
        {
            TenantId = source.TenantId,
            CreatedBy = authorId,
            UpdatedBy = authorId,
            Name = $"{source.Name} (copia)",
            Purpose = source.Purpose,
            Description = source.Description,
            UnitId = source.UnitId,
            PositionId = source.PositionId,
            SalaryMin = source.SalaryMin,
            SalaryMax = source.SalaryMax,
            Version = 1,
            Active = true,
        };

        foreach (var responsibility in source.Responsibilities)
        {
            successor.Responsibilities.Add(new JobTemplateResponsibility
            {
                TenantId = source.TenantId,
                Position = responsibility.Position,
                Text = responsibility.Text,
            });
        }

        foreach (var skill in source.Skills)
        {
            successor.Skills.Add(new JobTemplateSkill
            {
                TenantId = source.TenantId,
                Name = skill.Name,
                Required = skill.Required,
            });
        }

        db.JobTemplates.Add(successor);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "A copy with that name already exists; rename the template before cloning it again.",
                field: "name");
        }

        var documents = await db.JobTemplateDocuments.AsNoTracking()
            .Where(document => document.TemplateId == source.Id)
            .ToListAsync(cancellationToken);

        foreach (var document in documents)
        {
            db.JobTemplateDocuments.Add(new JobTemplateDocument
            {
                TenantId = source.TenantId,
                TemplateId = successor.Id,
                DocumentTypeId = document.DocumentTypeId,
                Required = document.Required,
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        var view = (await ToViewsAsync([successor], cancellationToken)).Single();

        await transaction.CommitAsync(cancellationToken);
        return view;
    }

    private IQueryable<JobTemplate> Query() =>
        db.JobTemplates
            .AsNoTracking()
            .Include(template => template.Responsibilities)
            .Include(template => template.Skills);

    private async Task<List<TemplateView>> ToViewsAsync(List<JobTemplate> templates, CancellationToken cancellationToken)
    {
        var positionIds = templates.Select(template => template.PositionId).Distinct().ToList();

        var templateIds = templates.Select(template => template.Id).ToList();

        var documents = await db.JobTemplateDocuments
            .AsNoTracking()
            .Where(document => templateIds.Contains(document.TemplateId))
            .Join(db.DocumentTypes, document => document.DocumentTypeId, type => type.Id, (document, type) => new
            {
                document.TemplateId,
                type.Name,
            })
            .ToListAsync(cancellationToken);

        var documentNames = documents
            .GroupBy(document => document.TemplateId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group.Select(document => document.Name).Order(StringComparer.Ordinal).ToList());

        var titles = await db.Positions
            .AsNoTracking()
            .Where(position => positionIds.Contains(position.Id))
            .ToDictionaryAsync(position => position.Id, position => position.Title, cancellationToken);

        return templates
            .Select(template => new TemplateView(
                template.Id,
                template.Name,
                template.Purpose,
                template.Description,
                template.UnitId,
                template.PositionId,
                titles.GetValueOrDefault(template.PositionId, string.Empty),
                template.SalaryMin,
                template.SalaryMax,
                template.Version,
                template.Active,
                template.Responsibilities
                    .OrderBy(responsibility => responsibility.Position)
                    .Select(responsibility => responsibility.Text)
                    .ToList(),
                template.Skills
                    .OrderBy(skill => skill.Name, StringComparer.Ordinal)
                    .Select(skill => new TemplateSkillView(skill.Name, skill.Required))
                    .ToList(),
                documentNames.GetValueOrDefault(template.Id)?.Count ?? 0,
                documentNames.GetValueOrDefault(template.Id) ?? []))
            .ToList();
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("A template query runs inside a tenant; none is bound.");

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.BindTenantAsync(tenantId, cancellationToken);

        return transaction;
    }
}


