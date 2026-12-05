using Cantera.Application.Abstractions;
using Cantera.Domain.Common;

namespace Cantera.Application.Licensing;

/// <summary>
/// TEN-05 and ADR-0005. Activation is the one write the licence has: it stores the signed file
/// where the reader looks and records the key, the seats and the dates for support. A document
/// that fails verification is refused before anything is written, so an old file stays in place.
/// </summary>
public interface ILicenseActivationStore
{
    Task<LicenseView> ActivateAsync(
        LicenseStatus verified,
        byte[] signature,
        string document,
        Guid actorId,
        CancellationToken cancellationToken);
}

public sealed class ActivateLicenseHandler(
    ILicenseStatusReader reader,
    ILicenseActivationStore store,
    IAuditContext auditContext)
{
    public async Task<LicenseView> HandleAsync(string? document, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(document))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "Send the license file as a document.",
                field: "document");
        }

        var verification = reader.Verify(document);

        if (verification.Status.State != LicenseState.Valid)
        {
            throw new DomainException(
                ErrorCodes.LicenseInvalid,
                verification.Status.Detail ?? "The license is not valid.");
        }

        var actorId = auditContext.ActorId
            ?? throw new InvalidOperationException("An activation has an actor; the endpoint is not guarded.");

        return await store.ActivateAsync(
            verification.Status,
            verification.Signature ?? [],
            document,
            actorId,
            cancellationToken);
    }
}
