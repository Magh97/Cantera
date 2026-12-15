using System.IO.Compression;
using System.Text;
using System.Globalization;
using System.Text.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Exports;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Domain.Pipeline;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Persistence.Configurations;
using Cantera.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Exports;

/// <summary>
/// T-115 and SYS-08. One zip: the three tables as CSV, every stored file under its hash, and a
/// manifest whose counts are the rows the CSVs carry. A file missing from disk is left out of the
/// zip and out of the manifest, because a manifest that promises bytes nobody has is worse than a
/// shorter list.
/// </summary>
public sealed class EfTenantExport(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IStorage storage,
    IClock clock,
    ISecretProtector protector) : ITenantExport
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ExportFile> CreateAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("An export runs inside a tenant; none is bound.");

        string candidatesCsv;
        string applicationsCsv;
        string contractsCsv;
        List<StoredFile> files;

        await using (var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken))
        {
            var candidates = await db.Candidates.AsNoTracking()
                .OrderBy(candidate => candidate.FullName)
                .ToListAsync(cancellationToken);

            var applications = await (
                from application in db.Applications.AsNoTracking()
                join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
                join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
                join stage in db.PipelineStages.AsNoTracking() on application.CurrentStageId equals stage.Id
                join channel in db.PublicationChannels.AsNoTracking() on application.SourceChannelId equals channel.Id
                select new
                {
                    application.Id,
                    application.CandidateId,
                    CandidateName = candidate.FullName,
                    application.VacancyId,
                    VacancyTitle = vacancy.TemplateSnapshot.PositionTitle,
                    Stage = stage.Name,
                    application.Status,
                    Channel = channel.Name,
                    application.CurrentSince,
                }).ToListAsync(cancellationToken);

            var contracts = await (
                from contract in db.Contracts.AsNoTracking()
                join application in db.Applications.AsNoTracking() on contract.ApplicationId equals application.Id
                join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
                join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
                select new
                {
                    contract.Id,
                    contract.ApplicationId,
                    CandidateName = candidate.FullName,
                    VacancyTitle = vacancy.TemplateSnapshot.PositionTitle,
                    contract.ContentHash,
                    contract.SignatureDate,
                    contract.SignerName,
                    contract.ContractType,
                    contract.StartDate,
                    contract.RegisteredAt,
                }).ToListAsync(cancellationToken);

            files = await db.StoredFiles.AsNoTracking()
                .OrderBy(file => file.CreatedAt)
                .ToListAsync(cancellationToken);

            candidatesCsv = Csv(
                ["Id", "FullName", "Email", "Phone", "Blocked", "AnonymizedAt", "LastActivityAt", "CreatedAt"],
                candidates.Select(candidate => new string?[]
                {
                    candidate.Id.ToString("D"),
                    candidate.FullName,
                    candidate.Email,
                    ProtectedText.RevealNullable(protector, candidate.Phone),
                    candidate.Blocked ? "true" : "false",
                    candidate.AnonymizedAt?.ToString("O"),
                    candidate.LastActivityAt.ToString("O"),
                    candidate.CreatedAt.ToString("O"),
                }));

            applicationsCsv = Csv(
                ["Id", "CandidateId", "CandidateName", "VacancyId", "VacancyTitle", "Stage", "Status", "SourceChannel", "CurrentSince"],
                applications.Select(application => new string?[]
                {
                    application.Id.ToString("D"),
                    application.CandidateId.ToString("D"),
                    application.CandidateName,
                    application.VacancyId.ToString("D"),
                    application.VacancyTitle,
                    application.Stage,
                    application.Status == ApplicationStatus.Active ? "active" : "closed",
                    application.Channel,
                    application.CurrentSince.ToString("O"),
                }));

            contractsCsv = Csv(
                ["Id", "ApplicationId", "CandidateName", "VacancyTitle", "ContentHash", "SignatureDate", "SignerName", "ContractType", "StartDate", "RegisteredAt"],
                contracts.Select(contract => new string?[]
                {
                    contract.Id.ToString("D"),
                    contract.ApplicationId.ToString("D"),
                    contract.CandidateName,
                    contract.VacancyTitle,
                    contract.ContentHash,
                    contract.SignatureDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    contract.SignerName,
                    ClosingWords.ToDatabase(contract.ContractType),
                    contract.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    contract.RegisteredAt.ToString("O"),
                }));

            await transaction.CommitAsync(cancellationToken);
        }

        using var buffer = new MemoryStream();

        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddText(zip, "candidates.csv", candidatesCsv);
            AddText(zip, "applications.csv", applicationsCsv);
            AddText(zip, "contracts.csv", contractsCsv);

            var included = new List<object>();

            foreach (var file in files)
            {
                try
                {
                    await using var source = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
                    var entry = zip.CreateEntry($"files/{file.Sha256}", CompressionLevel.Optimal);

                    await using (var target = entry.Open())
                    {
                        await source.CopyToAsync(target, cancellationToken);
                    }

                    included.Add(new
                    {
                        name = $"files/{file.Sha256}",
                        originalName = file.OriginalName,
                        sha256 = file.Sha256,
                        sizeBytes = file.SizeBytes,
                    });
                }
                catch (FileNotFoundException)
                {
                    // The bytes were deleted with the candidate's erasure; the row stays as history.
                }
            }

            var manifest = new
            {
                exportedAt = clock.UtcNow,
                candidates = candidatesCsv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length - 1,
                applications = applicationsCsv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length - 1,
                contracts = contractsCsv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length - 1,
                files = included,
            };

            AddText(
                zip,
                "manifest.json",
                JsonSerializer.Serialize(manifest, Json));
        }

        return new ExportFile(
            buffer.ToArray(),
            $"cantera-export-{clock.UtcNow:yyyyMMdd-HHmm}.zip");
    }

    private static void AddText(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string Csv(IEnumerable<string> headers, IEnumerable<IEnumerable<string?>> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(',', headers.Select(Escape)));

        foreach (var row in rows)
        {
            builder.AppendLine(string.Join(',', row.Select(Escape)));
        }

        return builder.ToString();
    }

    private static string Escape(string? value)
    {
        var text = value ?? string.Empty;

        return text.Contains(',', StringComparison.Ordinal)
            || text.Contains('"', StringComparison.Ordinal)
            || text.Contains('\n', StringComparison.Ordinal)
            || text.Contains('\r', StringComparison.Ordinal)
            ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : text;
    }
}
