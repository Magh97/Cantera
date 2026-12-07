using Cantera.Domain.Common;

namespace Cantera.Application.Clients;

/// <summary>V2-116. One placement with the client, the candidate and the fee snapshot.</summary>
public sealed record PlacementView(
    Guid Id,
    Guid ApplicationId,
    Guid OrganizationId,
    string OrganizationName,
    string CandidateName,
    string VacancyTitle,
    DateOnly StartDate,
    decimal SalaryMonthly,
    decimal FeePercentage,
    decimal FeeAmount,
    string FeeStatus,
    DateTimeOffset CreatedAt);

public sealed record ClientProfileView(
    Guid OrganizationId,
    decimal FeePercentage,
    string? ContactName,
    string? ContactEmail);

public sealed record ClientProfileCommand(
    decimal? FeePercentage, string? ContactName, string? ContactEmail);

/// <summary>V2-120. The activity of one client in the period.</summary>
public sealed record ClientReportRow(
    Guid OrganizationId,
    string OrganizationName,
    int Sent,
    int Accepted,
    int Rejected,
    int Placements,
    decimal FeesPending,
    decimal FeesPaid);

public interface IClientReportDirectory
{
    Task<IReadOnlyList<ClientReportRow>> ReadAsync(
        DateOnly? from, DateOnly? toDate, CancellationToken cancellationToken);
}

public interface IPlacementDirectory
{
    Task<IReadOnlyList<PlacementView>> ListAsync(
        Guid? organizationId, DateOnly? from, DateOnly? toDate, CancellationToken cancellationToken);

    Task<PlacementView?> ReadForApplicationAsync(Guid applicationId, CancellationToken cancellationToken);

    Task<PlacementView> SetFeeStatusAsync(Guid id, string? status, CancellationToken cancellationToken);
}

public interface IClientProfileDirectory
{
    Task<ClientProfileView> ReadAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<ClientProfileView> SaveAsync(
        Guid organizationId, ClientProfileCommand command, CancellationToken cancellationToken);
}

/// <summary>
/// V2-116 and V2-118. Placements and the client's fee percentage. The percentage is validated once;
/// the placement keeps the number it was calculated with.
/// </summary>
public sealed class PlacementHandlers(IPlacementDirectory placements)
{
    public Task<IReadOnlyList<PlacementView>> ListAsync(
        Guid? organizationId, DateOnly? from, DateOnly? toDate, CancellationToken cancellationToken) =>
        placements.ListAsync(organizationId, from, toDate, cancellationToken);

    public Task<PlacementView?> ReadForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken) =>
        placements.ReadForApplicationAsync(applicationId, cancellationToken);

    public Task<PlacementView> SetFeeStatusAsync(
        Guid id, string? status, CancellationToken cancellationToken)
    {
        var normalized = (status ?? string.Empty).Trim().ToLowerInvariant();

        if (normalized is not ("pending" or "paid"))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The fee status is pending or paid.", "status");
        }

        return placements.SetFeeStatusAsync(id, normalized, cancellationToken);
    }
}

public sealed class ClientReportHandlers(IClientReportDirectory reports)
{
    public Task<IReadOnlyList<ClientReportRow>> ReadAsync(
        DateOnly? from, DateOnly? toDate, CancellationToken cancellationToken) =>
        reports.ReadAsync(from, toDate, cancellationToken);
}

public sealed class ClientProfileHandlers(IClientProfileDirectory profiles)
{
    public Task<ClientProfileView> ReadAsync(Guid organizationId, CancellationToken cancellationToken) =>
        profiles.ReadAsync(organizationId, cancellationToken);

    public Task<ClientProfileView> SaveAsync(
        Guid organizationId, ClientProfileCommand command, CancellationToken cancellationToken)
    {
        if (command.FeePercentage is { } percentage && percentage is < 0 or > 100)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "The fee percentage is 0 to 100.", "feePercentage");
        }

        return profiles.SaveAsync(organizationId, command, cancellationToken);
    }
}
