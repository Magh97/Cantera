namespace Cantera.Domain.Interviews;

/// <summary>ITV-01. One interviewer of one interview. The pair is the primary key.</summary>
public sealed class InterviewPanel
{
    public Guid TenantId { get; set; }

    public Guid InterviewId { get; set; }

    public Guid UserId { get; set; }
}
