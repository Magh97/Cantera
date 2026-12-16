using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Audit;
using Cantera.Domain.Audit;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.Infrastructure.Audit;

/// <summary>
/// G4. Each closed UTC day of a tenant gets one digest under <c>&lt;Storage:Root&gt;/.audit-digests</c>.
/// The chain hash covers the day boundaries, the previous digest and every row in
/// (occurred_at, id) order; the signature is a keyed HMAC from the application key ring over the
/// canonical payload, so a row removed from the database, or a digest edited on disk, no longer
/// matches the next digest or the signature.
/// </summary>
public sealed class EfAuditDigestJob(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IClock clock,
    IAuditDigestSigner signer,
    string? storageRoot) : IAuditDigestJob
{
    private const int Version = 1;

    private static readonly byte[] AbsentMarker = [0];
    private static readonly byte[] PresentMarker = [1];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _root = Path.Combine(
        Path.GetFullPath(
            string.IsNullOrWhiteSpace(storageRoot)
                ? Path.Combine(AppContext.BaseDirectory, "storage")
                : storageRoot),
        ".audit-digests");

    public async Task<AuditDigestResult> RunAsync(CancellationToken cancellationToken)
    {
        var tenantId = currentTenant.TenantId
            ?? throw new InvalidOperationException("The audit digest runs inside a tenant; none is bound.");

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var target = today.AddDays(-1);
        var directory = Path.Combine(_root, tenantId.ToString("N"));
        var targetPath = Path.Combine(directory, FileName(target));

        if (File.Exists(targetPath))
        {
            _ = await LoadVerifiedAsync(directory, target, cancellationToken);
            return new AuditDigestResult(target, targetPath, 0, Created: false);
        }

        var last = await LastDigestAsync(directory, today, cancellationToken);
        var start = last is null ? target : last.Value.Date.AddDays(1);

        if (start > target)
        {
            return new AuditDigestResult(target, targetPath, 0, Created: false);
        }

        var previous = last?.ChainHash;
        var result = new AuditDigestResult(target, targetPath, 0, Created: false);

        for (var day = start; day <= target; day = day.AddDays(1))
        {
            var written = await WriteDayAsync(tenantId, directory, day, previous, cancellationToken);
            previous = written.ChainHash;

            if (written.Created)
            {
                result = new AuditDigestResult(day, written.Path, written.EntryCount, Created: true);
            }
        }

        return result;
    }

    private async Task<(string Path, string ChainHash, int EntryCount, bool Created)> WriteDayAsync(
        Guid tenantId,
        string directory,
        DateOnly day,
        string? previousChainHash,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, FileName(day));

        if (File.Exists(path))
        {
            var existing = await LoadVerifiedAsync(directory, day, cancellationToken);
            return (path, existing.ChainHash, 0, false);
        }

        var from = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var to = from.AddDays(1);

        await using var transaction = await db.BeginTenantTransactionAsync(tenantId, cancellationToken);

        var entries = await db.AuditLog.AsNoTracking()
            .Where(entry => entry.OccurredAt >= from && entry.OccurredAt < to)
            .OrderBy(entry => entry.OccurredAt)
            .ThenBy(entry => entry.Id)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var chainHash = ChainHash(tenantId, day, from, to, previousChainHash, entries);

        var unsigned = new DigestFile(
            Version,
            tenantId.ToString("D"),
            FileNameWithoutExtension(day),
            FormatInstant(from),
            FormatInstant(to),
            entries.Count,
            previousChainHash,
            chainHash,
            string.Empty);
        var file = unsigned with { Signature = signer.Sign(CanonicalPayload(unsigned)) };

        Directory.CreateDirectory(directory);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";

        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(file, Json), cancellationToken);

            try
            {
                File.Move(temporary, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                var existing = await LoadVerifiedAsync(directory, day, cancellationToken);
                return (path, existing.ChainHash, 0, false);
            }
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        return (path, chainHash, entries.Count, true);
    }

    private async Task<(DateOnly Date, string ChainHash)?> LastDigestAsync(
        string directory, DateOnly upTo, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        DateOnly? latestDate = null;

        foreach (var candidate in Directory.EnumerateFiles(directory, "*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(candidate);

            if (!DateOnly.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                || date > upTo)
            {
                continue;
            }

            if (latestDate is null || date > latestDate)
            {
                latestDate = date;
            }
        }

        if (latestDate is null)
        {
            return null;
        }

        var verified = await LoadVerifiedAsync(directory, latestDate.Value, cancellationToken);
        return (latestDate.Value, verified.ChainHash);
    }

    /// <summary>
    /// Reads a digest, verifies its signature and checks that its chain link points at the previous
    /// day's verified digest. A forged file, a deleted day in the middle of the chain or a broken
    /// link stops the worker instead of being silently adopted as the next previous hash.
    /// </summary>
    private async Task<VerifiedDigest> LoadVerifiedAsync(
        string directory, DateOnly day, CancellationToken cancellationToken)
    {
        var file = await ReadVerifiedFileAsync(directory, day, cancellationToken);

        if (file.PreviousChainHash is null)
        {
            foreach (var candidate in Directory.EnumerateFiles(directory, "*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(candidate);

                if (DateOnly.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var earlier)
                    && earlier < day)
                {
                    throw new InvalidOperationException(
                        $"The audit digest '{FileName(day)}' has no previous hash but earlier digests exist.");
                }
            }
        }
        else
        {
            var previousDay = day.AddDays(-1);
            var previousPath = Path.Combine(directory, FileName(previousDay));

            if (!File.Exists(previousPath))
            {
                throw new InvalidOperationException(
                    $"The audit digest chain is missing {FileName(previousDay)} before {FileName(day)}.");
            }

            var previous = await ReadVerifiedFileAsync(directory, previousDay, cancellationToken);

            if (!string.Equals(previous.ChainHash, file.PreviousChainHash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The audit digest chain between {FileName(previousDay)} and {FileName(day)} does not match.");
            }
        }

        return new VerifiedDigest(file.ChainHash);
    }

    private async Task<DigestFile> ReadVerifiedFileAsync(
        string directory, DateOnly day, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, FileName(day));
        await using var stream = File.OpenRead(path);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;

        var previousElement = root.TryGetProperty("previousChainHash", out var previousValue)
            ? previousValue
            : default;

        var file = new DigestFile(
            root.GetProperty("version").GetInt32(),
            root.GetProperty("tenantId").GetString() ?? string.Empty,
            root.GetProperty("date").GetString() ?? string.Empty,
            root.GetProperty("from").GetString() ?? string.Empty,
            root.GetProperty("to").GetString() ?? string.Empty,
            root.GetProperty("entryCount").GetInt32(),
            previousElement.ValueKind == JsonValueKind.String ? previousElement.GetString() : null,
            root.GetProperty("chainHash").GetString() ?? string.Empty,
            root.GetProperty("signature").GetString() ?? string.Empty);

        if (!string.Equals(file.Date, FileNameWithoutExtension(day), StringComparison.Ordinal)
            || !string.Equals(
                file.TenantId.Replace("-", string.Empty, StringComparison.Ordinal),
                Path.GetFileName(directory),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The audit digest '{path}' does not belong to this day and tenant.");
        }

        if (string.IsNullOrWhiteSpace(file.ChainHash)
            || !signer.Verify(CanonicalPayload(file), file.Signature))
        {
            throw new InvalidOperationException($"The audit digest '{path}' has an invalid signature.");
        }

        return file;
    }

    private sealed record VerifiedDigest(string ChainHash);

    private static string ChainHash(
        Guid tenantId,
        DateOnly day,
        DateTimeOffset from,
        DateTimeOffset to,
        string? previousChainHash,
        IReadOnlyList<AuditEntry> entries)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        Feed(hash, "cantera-audit-digest-v1");
        Feed(hash, tenantId.ToString("D"));
        Feed(hash, FileNameWithoutExtension(day));
        Feed(hash, FormatInstant(from));
        Feed(hash, FormatInstant(to));
        Feed(hash, previousChainHash);

        foreach (var entry in entries)
        {
            Feed(hash, entry.Id.ToString("D"));
            Feed(hash, entry.TenantId.ToString("D"));
            Feed(hash, entry.ActorId?.ToString("D"));
            Feed(hash, entry.ActorRole);
            Feed(hash, entry.Entity);
            Feed(hash, entry.EntityId?.ToString("D"));
            Feed(hash, entry.Action);
            Feed(hash, entry.Before);
            Feed(hash, entry.After);
            Feed(hash, entry.Reason);
            Feed(hash, entry.Ip?.ToString());
            Feed(hash, entry.CorrelationId.ToString("D"));
            Feed(hash, FormatInstant(entry.OccurredAt));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static void Feed(IncrementalHash hash, string? value)
    {
        if (value is null)
        {
            hash.AppendData(AbsentMarker.AsSpan());
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(value);
        hash.AppendData(PresentMarker.AsSpan());

        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
        hash.AppendData(length);
        hash.AppendData(bytes);
    }

    private static string CanonicalPayload(DigestFile file) =>
        string.Join("\n",
        [
            $"version={file.Version.ToString(CultureInfo.InvariantCulture)}",
            $"tenantId={file.TenantId}",
            $"date={file.Date}",
            $"from={file.From}",
            $"to={file.To}",
            $"entryCount={file.EntryCount.ToString(CultureInfo.InvariantCulture)}",
            $"previousChainHash={file.PreviousChainHash ?? "-"}",
            $"chainHash={file.ChainHash}",
        ]);

    private static string FileName(DateOnly day) => FileNameWithoutExtension(day) + ".json";

    private static string FileNameWithoutExtension(DateOnly day) =>
        day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string FormatInstant(DateTimeOffset instant) =>
        instant.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    private sealed record DigestFile(
        int Version,
        string TenantId,
        string Date,
        string From,
        string To,
        int EntryCount,
        string? PreviousChainHash,
        string ChainHash,
        string Signature);
}
