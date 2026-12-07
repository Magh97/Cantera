using Cantera.Domain.Candidates;

namespace Cantera.Application.Candidates;

/// <summary>V2-015. One section of the record and whether it is done or still ahead.</summary>
public sealed record PortalSectionView(
    string Key,
    string Name,
    string Status,
    bool Available,
    string? Detail);

/// <summary>V2-015. The progress the portal shows: the sections, the completed count and the percentage.</summary>
public sealed record PortalProgressView(
    int Percent,
    int Completed,
    int Total,
    IReadOnlyList<PortalSectionView> Sections);

/// <summary>V2-015. The personal block without the clear CURP or NSS: only their mask and presence.</summary>
public sealed record PortalPersonalView(
    string? CurpMasked,
    bool HasCurp,
    string? NssMasked,
    bool HasNss,
    DateOnly? BirthDate,
    string? Street,
    string? ExteriorNumber,
    string? InteriorNumber,
    string? Neighborhood,
    string? City,
    string? State,
    string? PostalCode,
    string? EmergencyName,
    string? EmergencyRelationship,
    string? EmergencyPhone);

/// <summary>V2-015. A document as the portal will show it when V2-017 fills the list.</summary>
public sealed record PortalDocumentView(
    Guid Id,
    string TypeKey,
    string TypeName,
    string Status,
    string? Reason);

/// <summary>V2-015. The current photo, filled by V2-016.</summary>
public sealed record PortalPhotoView(Guid FileId, string Mime, DateTimeOffset UpdatedAt);

/// <summary>V2-063. Where the candidate's last finalist stands, as the portal reads it.</summary>
public sealed record PortalFinalistView(string Status, string Vacancy, DateTimeOffset UpdatedAt);

/// <summary>V2-015. The record the candidate reads and edits. Photo and documents arrive with their tasks.</summary>
public sealed record PortalRecordView(
    Guid CandidateId,
    string FullName,
    string Email,
    string? Phone,
    PortalPersonalView Personal,
    PortalProgressView Progress,
    string NextStep,
    PortalPhotoView? Photo,
    IReadOnlyList<PortalDocumentView> Documents,
    PortalFinalistView? Finalist);

/// <summary>V2-015. Only the identifier is optional after the first save; the rest of the block is always replaced.</summary>
public sealed record PortalRecordCommand(
    string? Curp,
    string? Nss,
    DateOnly BirthDate,
    string Street,
    string ExteriorNumber,
    string? InteriorNumber,
    string Neighborhood,
    string City,
    string State,
    string PostalCode,
    string EmergencyName,
    string EmergencyRelationship,
    string EmergencyPhone);

public interface IPortalRecordDirectory
{
    Task<PortalRecordView> ReadAsync(Guid candidateId, CancellationToken cancellationToken);

    /// <summary>V2-024. RH reads the same record; a blocked candidate is still reviewable.</summary>
    Task<PortalRecordView> ReadForHrAsync(Guid candidateId, CancellationToken cancellationToken);

    Task<PortalRecordView> SavePersonalAsync(
        Guid candidateId, PortalRecordCommand command, CancellationToken cancellationToken);
}

/// <summary>V2-015. The portal record reads and writes only the candidate of the token.</summary>
public sealed class ReadPortalRecordHandler(IPortalRecordDirectory records)
{
    public Task<PortalRecordView> HandleAsync(Guid candidateId, CancellationToken cancellationToken) =>
        records.ReadAsync(candidateId, cancellationToken);
}

public sealed class SavePortalRecordHandler(IPortalRecordDirectory records)
{
    public Task<PortalRecordView> HandleAsync(
        Guid candidateId, PortalRecordCommand command, CancellationToken cancellationToken) =>
        records.SavePersonalAsync(candidateId, command, cancellationToken);
}

public sealed class ReadCandidateRecordHandler(IPortalRecordDirectory records)
{
    public Task<PortalRecordView> HandleAsync(Guid candidateId, CancellationToken cancellationToken) =>
        records.ReadForHrAsync(candidateId, cancellationToken);
}

/// <summary>V2-027 and V2-063. The progress, the next step and the finalist state without the rest of the record.</summary>
public sealed record PortalProgressResult(
    PortalProgressView Progress, string NextStep, PortalFinalistView? Finalist);

public sealed class ReadPortalProgressHandler(IPortalRecordDirectory records)
{
    public async Task<PortalProgressResult> HandleAsync(
        Guid candidateId, CancellationToken cancellationToken)
    {
        var record = await records.ReadAsync(candidateId, cancellationToken);
        return new PortalProgressResult(record.Progress, record.NextStep, record.Finalist);
    }
}

/// <summary>
/// V2-015. The single calculation of the record progress. V2-027 exposes it on its own route and
/// the later releases fill the sections that are not available yet.
/// </summary>
public static class PortalProgress
{
    public static PortalProgressView Compute(
        bool personalComplete,
        bool photoComplete,
        bool documentsComplete,
        bool healthComplete,
        bool appointmentScheduled,
        bool contractRegistered)
    {
        var sections = new List<PortalSectionView>
        {
            new("personal", "Datos personales", personalComplete ? "complete" : "pending", true, null),
            new("photo", "Foto del candidato", photoComplete ? "complete" : "pending", true, null),
            new("documents", "Documentos", documentsComplete ? "complete" : "pending", true, null),
            new("health", "Cuestionario de salud", healthComplete ? "complete" : "pending", true, null),
            new(
                "appointment",
                "Cita y contrato",
                contractRegistered ? "complete" : "pending",
                appointmentScheduled || contractRegistered,
                contractRegistered ? "Contrato registrado." : appointmentScheduled ? "Cita agendada." : "Aún no hay cita."),
        };

        var completed = sections.Count(section => section.Status == "complete");

        return new PortalProgressView(
            (int)Math.Round(completed * 100.0 / sections.Count, MidpointRounding.AwayFromZero),
            completed,
            sections.Count,
            sections);
    }

    public static string NextStep(
        bool personalComplete,
        bool photoComplete,
        bool documentsComplete,
        bool healthComplete,
        bool contractRegistered)
    {
        if (contractRegistered)
        {
            return "Contrato registrado";
        }

        if (!personalComplete)
        {
            return "Datos personales";
        }

        if (!photoComplete)
        {
            return "Foto del candidato";
        }

        if (!documentsComplete)
        {
            return "Documentos";
        }

        if (!healthComplete)
        {
            return "Cuestionario de salud";
        }

        return "Cita y contrato";
    }
}
