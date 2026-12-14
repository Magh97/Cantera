using System.Globalization;
using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Domain.Common;
using Cantera.Domain.Health;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Health;

/// <summary>
/// V2-037. The export takes the dashboard snapshot and adds the answer and procedure rows behind
/// it with the same filters. The workbook is built after the transaction, and the audit entry with
/// the filters and the counts is part of the same transaction that read the rows.
/// </summary>
public sealed class EfHealthExportDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IHealthDashboardDirectory dashboard,
    IAuditWriter audit,
    IClock clock,
    ISecretProtector protector) : IHealthExportDirectory
{
    private const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public async Task<HealthReportFile> ExportAsync(
        string? status,
        Guid? ruleId,
        CancellationToken cancellationToken)
    {
        var snapshot = await dashboard.GetAsync(status, ruleId, cancellationToken);
        var procedureFilter = ParseStatus(status);
        var candidateIds = snapshot.Candidates.Select(row => row.CandidateId).ToList();

        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var answers = snapshot.QuestionnaireId is { } questionnaireId && candidateIds.Count > 0
            ? await AnswerRowsAsync(snapshot, questionnaireId, candidateIds, cancellationToken)
            : [];

        var procedures = candidateIds.Count > 0
            ? await ProcedureRowsAsync(snapshot, candidateIds, procedureFilter, ruleId, cancellationToken)
            : [];

        await audit.WriteAsync(
            entity: "health_export",
            entityId: null,
            action: "export",
            before: null,
            after: new
            {
                status,
                ruleId,
                candidates = snapshot.Candidates.Count,
                answers = answers.Count,
                procedures = procedures.Count,
            },
            reason: null,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var content = HealthExportWorkbook.Build(new HealthExportData(snapshot, answers, procedures));
        var fileName = $"salud-{clock.UtcNow.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture)}.xlsx";

        return new HealthReportFile(content, fileName, ContentType);
    }

    private async Task<List<HealthExportAnswerRow>> AnswerRowsAsync(
        HealthDashboardView snapshot,
        Guid questionnaireId,
        List<Guid> candidateIds,
        CancellationToken cancellationToken)
    {
        var rows = await db.HealthAnswers.AsNoTracking()
            .Where(row => row.QuestionnaireId == questionnaireId && candidateIds.Contains(row.CandidateId))
            .ToListAsync(cancellationToken);

        var candidateNames = snapshot.Candidates
            .ToDictionary(row => row.CandidateId, row => row.CandidateName);

        var questions = snapshot.Questions.ToDictionary(row => row.QuestionId);

        var labels = snapshot.Questions
            .ToDictionary(
                question => question.QuestionId,
                question => question.Distribution.ToDictionary(option => option.OptionId, option => option.Label));

        var answers = new List<HealthExportAnswerRow>();

        foreach (var row in rows)
        {
            if (!IsAnswered(row) || !questions.TryGetValue(row.QuestionId, out var question))
            {
                continue;
            }

            answers.Add(new HealthExportAnswerRow(
                row.CandidateId,
                candidateNames.GetValueOrDefault(row.CandidateId, string.Empty),
                question.Text,
                Text(row, labels.GetValueOrDefault(row.QuestionId))));
        }

        return answers
            .OrderBy(row => row.CandidateName)
            .ThenBy(row => row.QuestionText)
            .ToList();
    }

    private async Task<List<HealthExportProcedureRow>> ProcedureRowsAsync(
        HealthDashboardView snapshot,
        List<Guid> candidateIds,
        HealthProcedureStatus? status,
        Guid? ruleId,
        CancellationToken cancellationToken)
    {
        var query = db.HealthProcedures.AsNoTracking()
            .Where(row => candidateIds.Contains(row.CandidateId));

        if (status is { } wanted)
        {
            query = query.Where(row => row.Status == wanted);
        }

        if (ruleId is { } rule)
        {
            query = query.Where(row => row.RuleId == rule);
        }

        var rows = await query
            .OrderByDescending(row => row.OpenedAt)
            .ToListAsync(cancellationToken);

        var candidateNames = snapshot.Candidates
            .ToDictionary(row => row.CandidateId, row => row.CandidateName);

        var rules = snapshot.Rules.ToDictionary(row => row.RuleId);

        var userIds = rows
            .Where(row => row.AssignedTo is not null)
            .Select(row => row.AssignedTo!.Value)
            .Distinct()
            .ToList();

        var users = await db.UserAccounts.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.FullName, cancellationToken);

        return rows
            .Select(row =>
            {
                var rule = rules.GetValueOrDefault(row.RuleId);

                return new HealthExportProcedureRow(
                    row.Id,
                    candidateNames.GetValueOrDefault(row.CandidateId, string.Empty),
                    rule?.Name ?? string.Empty,
                    rule?.ProcedureKey ?? string.Empty,
                    HealthWords.Priority(row.Priority),
                    HealthWords.Procedure(row.Status),
                    row.OpenedAt,
                    row.AttendedAt,
                    row.AssignedTo is { } assigned ? users.GetValueOrDefault(assigned) : null,
                    ProtectedText.RevealNullable(protector, row.Notes));
            })
            .ToList();
    }

    private string Text(HealthAnswer answer, Dictionary<Guid, string>? labels)
    {
        if (answer.OptionId is { } option && labels is not null && labels.TryGetValue(option, out var label))
        {
            return label;
        }

        var (text, number) = ProtectedText.DecodeAnswer(protector, answer.TextValue, answer.NumberValue);

        if (number is { } parsedNumber)
        {
            return parsedNumber.ToString(CultureInfo.InvariantCulture);
        }

        if (answer.BooleanValue is { } boolean)
        {
            return boolean ? "Sí" : "No";
        }

        return text ?? string.Empty;
    }

    private static bool IsAnswered(HealthAnswer answer) =>
        answer.OptionId is not null
        || !string.IsNullOrWhiteSpace(answer.TextValue)
        || answer.NumberValue is not null
        || answer.BooleanValue is not null;

    private static HealthProcedureStatus? ParseStatus(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim() switch
        {
            "open" => HealthProcedureStatus.Open,
            "attended" => HealthProcedureStatus.Attended,
            _ => throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The status is open or attended.",
                field: "status"),
        };
    }

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A health export reads inside a tenant; none is bound.");
}
