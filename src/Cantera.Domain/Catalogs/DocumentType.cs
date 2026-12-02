namespace Cantera.Domain.Catalogs;

/// <summary>
/// TPL-10. A kind of document a hire needs: identification, address proof, tax certificate,
/// degree, background check, other. Six are seeded and builtin; a tenant adds its own.
/// <c>RetainWithCandidate</c> is the retention rule of 0.4.1 and travels with the type because
/// what may be kept depends on what it is.
/// </summary>
public sealed class DocumentType
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsBuiltin { get; set; }

    public bool RetainWithCandidate { get; set; } = true;

    public bool Active { get; set; } = true;
}

/// <summary>
/// TPL-11. A type in a template's checklist, mandatory or optional. The key is the pair, so the
/// same document cannot be asked for twice — and the refusal happens in the use case, with a
/// code the screen can show, before the primary key has to complain.
/// </summary>
public sealed class JobTemplateDocument
{
    public Guid TenantId { get; set; }

    public Guid TemplateId { get; set; }

    public Guid DocumentTypeId { get; set; }

    public bool Required { get; set; } = true;
}
