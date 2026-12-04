using Cantera.Domain.Pipeline;

namespace Cantera.Application.Pipeline;

/// <summary>
/// PIP-01. The eight stages every tenant is born with (SCHEMA.md section 6). They are data, not
/// schema: a tenant renames them and moves their position, and the key stays what the seed and the
/// API share. The first six advance a search; the last two end it.
/// </summary>
public static class PipelineCatalog
{
    public static readonly IReadOnlyList<(string Key, string Name, StageKind Kind, short Position)> FixedStages =
    [
        ("received", "Recepción", StageKind.Active, 1),
        ("screening", "Filtro", StageKind.Active, 2),
        ("interview", "Entrevista", StageKind.Active, 3),
        ("finalist", "Finalista", StageKind.Active, 4),
        ("offer", "Oferta", StageKind.Active, 5),
        ("hired", "Contratado", StageKind.Active, 6),
        ("rejected", "Rechazado", StageKind.Rejected, 7),
        ("withdrawn", "Retirado", StageKind.Withdrawn, 8),
    ];

    /// <summary>The seed, as rows for one tenant. Provisioning and the repair command both use it.</summary>
    public static IReadOnlyList<PipelineStage> StagesFor(Guid tenantId) =>
        FixedStages
            .Select(stage => new PipelineStage
            {
                TenantId = tenantId,
                Key = stage.Key,
                Name = stage.Name,
                Kind = stage.Kind,
                Position = stage.Position,
            })
            .ToList();
}
