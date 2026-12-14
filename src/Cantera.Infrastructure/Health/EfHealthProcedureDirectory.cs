using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Common;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Health;

/// <summary>
/// V2-034. The procedures a submitted answer opens. RH sees the queue, assigns a responsible,
/// leaves notes and attends one once; every action appends to the consultation log, which is read
/// and never edited.
/// </summary>
public sealed class EfHealthProcedureDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    IClock clock,
    ISecretProtector protector) : IHealthProcedureDirectory
{
    private const int NoteLimit = 1000;

    public async Task<IReadOnlyList<HealthProcedureView>> ListAsync(
        string? status,
        string? priority,
        Guid? candidateId,
        Guid? ruleId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var query = db.HealthProcedures.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
        {
            var wanted = ParseStatus(status);
            query = query.Where(row => row.Status == wanted);
        }

        if (!string.IsNullOrWhiteSpace(priority))
        {
            var wanted = ParsePriority(priority);
            query = query.Where(row => row.Priority == wanted);
        }

        if (candidateId is { } candidate)
        {
            query = query.Where(row => row.CandidateId == candidate);
        }

        if (ruleId is { } rule)
        {
            query = query.Where(row => row.RuleId == rule);
        }

        var rows = await query
            .OrderByDescending(row => row.OpenedAt)
            .Take(200)
            .ToListAsync(cancellationToken);

        var views = await ToViewsAsync(rows, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return views
            .OrderBy(view => view.Status == "open" ? 0 : 1)
            .ThenByDescending(view => view.Priority)
            .ThenByDescending(view => view.OpenedAt)
            .ToList();
    }

    public async Task<HealthProcedureDetailView> GetAsync(
        Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var procedure = await db.HealthProcedures.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The health procedure does not exist.");

        var view = (await ToViewsAsync([procedure], cancellationToken)).Single();
        var detail = new HealthProcedureDetailView(view, await ReadLogAsync(id, cancellationToken));

        await transaction.CommitAsync(cancellationToken);
        return detail;
    }

    public async Task<HealthProcedureDetailView> UpdateAsync(
        Guid id,
        HealthProcedureUpdateCommand command,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var procedure = await db.HealthProcedures
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The health procedure does not exist.");

        EnsureOpen(procedure);

        var changed = new List<string>();
        string? plainNote = null;

        if (!string.IsNullOrWhiteSpace(command.Priority))
        {
            procedure.Priority = ParsePriority(command.Priority);
            changed.Add("priority");
        }

        if (!string.IsNullOrWhiteSpace(command.Notes))
        {
            plainNote = Required(command.Notes, "notes", NoteLimit);
            procedure.Notes = ProtectedText.Protect(protector, plainNote);
            changed.Add("notes");
        }

        if (command.AssignedTo is { } assignedTo)
        {
            await EnsureUserAsync(assignedTo, cancellationToken);
            procedure.AssignedTo = assignedTo;
            changed.Add("assignedTo");
        }

        if (changed.Count == 0)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The update names a priority, a note or a responsible.",
                field: "priority");
        }

        await db.SaveChangesAsync(cancellationToken);

        db.HealthProcedureLogs.Add(new HealthProcedureLog
        {
            TenantId = TenantId(),
            ProcedureId = procedure.Id,
            ActorId = actorId,
            Action = changed.Contains("assignedTo") ? "assigned" : "updated",
            Note = plainNote is null ? null : ProtectedText.Protect(protector, plainNote),
            OccurredAt = now,
        });

        await audit.WriteAsync(
            entity: "health_procedure",
            entityId: procedure.Id,
            action: "update",
            before: null,
            after: new
            {
                status = HealthWords.Procedure(procedure.Status),
                priority = HealthWords.Priority(procedure.Priority),
                assignedTo = procedure.AssignedTo,
                fields = changed,
            },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<HealthProcedureDetailView> AttendAsync(
        Guid id,
        string? note,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var text = Required(note, "note", NoteLimit);

        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var procedure = await db.HealthProcedures
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The health procedure does not exist.");

        EnsureOpen(procedure);

        procedure.Status = HealthProcedureStatus.Attended;
        procedure.AttendedAt = now;
        procedure.AttendedBy = actorId;
        procedure.Notes = ProtectedText.Protect(protector, text);

        db.HealthProcedureLogs.Add(new HealthProcedureLog
        {
            TenantId = TenantId(),
            ProcedureId = procedure.Id,
            ActorId = actorId,
            Action = "attended",
            Note = ProtectedText.Protect(protector, text),
            OccurredAt = now,
        });

        await audit.WriteAsync(
            entity: "health_procedure",
            entityId: procedure.Id,
            action: "attend",
            before: new { status = "open" },
            after: new { status = "attended", priority = HealthWords.Priority(procedure.Priority) },
            reason: text,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    private async Task<IReadOnlyList<HealthProcedureView>> ToViewsAsync(
        List<HealthProcedure> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var candidateIds = rows.Select(row => row.CandidateId).Distinct().ToList();
        var ruleIds = rows.Select(row => row.RuleId).Distinct().ToList();
        var userIds = rows
            .SelectMany(row => new[] { row.AssignedTo, row.AttendedBy })
            .Where(value => value is not null)
            .Select(value => value!.Value)
            .Distinct()
            .ToList();

        var candidates = await db.Candidates.AsNoTracking()
            .Where(candidate => candidateIds.Contains(candidate.Id))
            .ToDictionaryAsync(candidate => candidate.Id, candidate => candidate.FullName, cancellationToken);

        var rules = await db.HealthRules.AsNoTracking()
            .Where(rule => ruleIds.Contains(rule.Id))
            .ToDictionaryAsync(rule => rule.Id, cancellationToken);

        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        return rows
            .Select(row =>
            {
                var rule = rules.GetValueOrDefault(row.RuleId);

                return new HealthProcedureView(
                    row.Id,
                    row.CandidateId,
                    candidates.GetValueOrDefault(row.CandidateId, string.Empty),
                    row.RuleId,
                    rule?.Name ?? string.Empty,
                    rule?.ProcedureKey ?? string.Empty,
                    rule?.AlertText,
                    HealthWords.Procedure(row.Status),
                    HealthWords.Priority(row.Priority),
                    ProtectedText.RevealNullable(protector, row.Notes),
                    row.AssignedTo,
                    row.AssignedTo is { } assigned ? users.GetValueOrDefault(assigned) : null,
                    row.OpenedAt,
                    row.AttendedAt,
                    row.AttendedBy,
                    row.AttendedBy is { } attended ? users.GetValueOrDefault(attended) : null);
            })
            .ToList();
    }

    private async Task<IReadOnlyList<HealthProcedureLogView>> ReadLogAsync(
        Guid procedureId, CancellationToken cancellationToken)
    {
        var rows = await db.HealthProcedureLogs.AsNoTracking()
            .Where(row => row.ProcedureId == procedureId)
            .OrderBy(row => row.OccurredAt)
            .ToListAsync(cancellationToken);

        var userIds = rows
            .Where(row => row.ActorId is not null)
            .Select(row => row.ActorId!.Value)
            .Distinct()
            .ToList();

        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        return rows
            .Select(row => new HealthProcedureLogView(
                row.Id,
                row.Action,
                ProtectedText.RevealNullable(protector, row.Note),
                row.ActorId,
                row.ActorId is { } actor ? users.GetValueOrDefault(actor) : null,
                row.OccurredAt))
            .ToList();
    }

    private async Task EnsureUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var exists = await db.UserAccounts.AsNoTracking()
            .AnyAsync(user => user.Id == userId && user.Active, cancellationToken);

        if (!exists)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The responsible is not an active account of this tenant.",
                field: "assignedTo");
        }
    }

    private static void EnsureOpen(HealthProcedure procedure)
    {
        if (procedure.Status != HealthProcedureStatus.Open)
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The health procedure is already attended.",
                field: "status");
        }
    }

    private static string Required(string? value, string field, int maxLength)
    {
        var trimmed = (value ?? string.Empty).Trim();

        if (trimmed.Length == 0 || trimmed.Length > maxLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"The field is required and at most {maxLength} characters.",
                field: field);
        }

        return trimmed;
    }

    private static HealthProcedureStatus ParseStatus(string value) => value.Trim() switch
    {
        "open" => HealthProcedureStatus.Open,
        "attended" => HealthProcedureStatus.Attended,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "The status is open or attended.",
            field: "status"),
    };

    private static HealthProcedurePriority ParsePriority(string value) => value.Trim() switch
    {
        "low" => HealthProcedurePriority.Low,
        "medium" => HealthProcedurePriority.Medium,
        "high" => HealthProcedurePriority.High,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "The priority is low, medium or high.",
            field: "priority"),
    };

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A health procedure is edited inside a tenant; none is bound.");
}
