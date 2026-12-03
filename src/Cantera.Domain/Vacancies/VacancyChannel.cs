namespace Cantera.Domain.Vacancies;

/// <summary>
/// JOB-03. A channel the vacancy is published on, with the template that renders its text: the same
/// chair is announced differently on LinkedIn than on the internal board.
/// </summary>
public sealed class VacancyChannel
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid VacancyId { get; set; }

    public Guid ChannelId { get; set; }

    public Guid PublicationTemplateId { get; set; }

    public List<PublicationRecord> Publications { get; } = [];
}

public enum PublicationStatus
{
    Published,
    Paused,
    Closed,
}

/// <summary>
/// JOB-04. What was published, where it can be read and what it cost. A publication with status
/// <c>published</c> without a URL is not a publication: nobody can find it, so the table refuses it.
/// </summary>
public sealed class PublicationRecord
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public Guid VacancyChannelId { get; set; }

    public DateTimeOffset PublishedAt { get; set; }

    public string? Url { get; set; }

    public PublicationStatus Status { get; set; } = PublicationStatus.Published;

    public decimal Cost { get; set; }

    public Guid RecordedBy { get; set; }
}
