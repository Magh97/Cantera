namespace Cantera.Application.Candidates;

/// <summary>V2-074. The appointment and the contract as the portal reads them.</summary>
public sealed record PortalAppointmentView(
    DateTimeOffset ScheduledAt,
    string Mode,
    string? Place,
    string Status);

public sealed record PortalContractStateView(
    string ContractType,
    DateOnly SignatureDate,
    DateOnly StartDate,
    DateOnly? EndDate);

public sealed record PortalContractView(
    Guid? ApplicationId,
    PortalAppointmentView? Appointment,
    PortalContractStateView? Contract);

public interface IPortalContractDirectory
{
    Task<PortalContractView> ReadAsync(Guid candidateId, CancellationToken cancellationToken);
}

public sealed class ReadPortalContractHandler(IPortalContractDirectory contracts)
{
    public Task<PortalContractView> HandleAsync(Guid candidateId, CancellationToken cancellationToken) =>
        contracts.ReadAsync(candidateId, cancellationToken);
}
