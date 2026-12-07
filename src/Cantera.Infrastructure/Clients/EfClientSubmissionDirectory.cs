using Cantera.Application.Abstractions;
using Cantera.Application.Clients;
using Cantera.Application.Notifications;
using Cantera.Domain.Clients;
using Cantera.Domain.Common;
using Cantera.Domain.Org;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cantera.Infrastructure.Clients;

/// <summary>
/// V2-111. The submission between the agency and one client. The client that owns the row is the
/// only membership that answers it; an administrator may answer on its behalf.
/// </summary>
public sealed class EfClientSubmissionDirectory(
    CanteraDbContext db,
    ICurrentTenant currentTenant,
    IAuditWriter audit,
    INotifier notifier,
    IClock clock) : IClientSubmissionDirectory
{
    public async Task<IReadOnlyList<ClientSubmissionView>> ListForApplicationAsync(
        Guid applicationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var rows = await (
            from submission in db.ClientSubmissions.AsNoTracking()
            join organization in db.Organizations.AsNoTracking()
                on submission.OrganizationId equals organization.Id
            join application in db.Applications.AsNoTracking() on submission.ApplicationId equals application.Id
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            where submission.ApplicationId == applicationId
            orderby submission.CreatedAt descending
            select new
            {
                submission,
                OrganizationName = organization.Name,
                application.CandidateId,
                CandidateName = candidate.FullName,
                Vacancy = vacancy,
            }).ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows
            .Select(row => View(
                row.submission,
                row.CandidateId,
                row.CandidateName,
                row.Vacancy.TemplateSnapshot.Name,
                row.OrganizationName))
            .ToList();
    }

    public async Task<IReadOnlyList<ClientSubmissionView>> ListForOrganizationAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var organization = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == organizationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The organization does not exist.");

        var rows = await (
            from submission in db.ClientSubmissions.AsNoTracking()
            join application in db.Applications.AsNoTracking() on submission.ApplicationId equals application.Id
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            where submission.OrganizationId == organizationId
            orderby submission.CreatedAt descending
            select new
            {
                submission,
                application.CandidateId,
                CandidateName = candidate.FullName,
                Vacancy = vacancy,
            }).ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows
            .Select(row => View(
                row.submission,
                row.CandidateId,
                row.CandidateName,
                row.Vacancy.TemplateSnapshot.Name,
                organization.Name))
            .ToList();
    }

    public async Task<ClientSubmissionView> SendAsync(
        Guid applicationId, Guid organizationId, Guid actorId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == applicationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The application does not exist.");

        var organization = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == organizationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The organization does not exist.");

        if (organization.Kind != OrganizationKinds.Client)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "A submission is sent to a client organization.", "organizationId");
        }

        var submission = new ClientSubmission
        {
            TenantId = TenantId(),
            ApplicationId = application.Id,
            OrganizationId = organization.Id,
            SentBy = actorId,
            SentAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.ClientSubmissions.Add(submission);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure)
            when (failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "The application already has an active submission to this client.",
                "applicationId");
        }

        await audit.WriteAsync(
            entity: "client_submission",
            entityId: submission.Id,
            action: "send",
            before: null,
            after: new { applicationId, organizationId, status = "sent" },
            reason: null,
            cancellationToken);

        var clientEmails = await ClientEmailsAsync(organization.Id, cancellationToken);

        await notifier.QueueAsync(
            clientEmails.Select(email => new RequestNotification(
                NotificationKeys.ClientSubmissionSent, email, submission.ApplicationId)).ToList(),
            cancellationToken);

        var names = await NamesAsync(applicationId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return View(submission, names.CandidateId, names.CandidateName, names.VacancyTitle, organization.Name);
    }

    public Task<ClientSubmissionView> AcceptAsync(
        Guid id, Guid actorId, CancellationToken cancellationToken) =>
        TransitionAsync(id, actorId, submission => submission.Accept(actorId, clock.UtcNow), "accept", null, cancellationToken);

    public Task<ClientSubmissionView> RejectAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken) =>
        TransitionAsync(
            id,
            actorId,
            submission => submission.Reject(actorId, reason, clock.UtcNow),
            "reject",
            reason,
            cancellationToken);

    public Task<ClientSubmissionView> WithdrawAsync(
        Guid id, string? reason, Guid actorId, CancellationToken cancellationToken) =>
        TransitionAsync(
            id,
            actorId,
            submission => submission.Withdraw(actorId, reason, clock.UtcNow),
            "withdraw",
            reason,
            cancellationToken);

    private async Task<ClientSubmissionView> TransitionAsync(
        Guid id,
        Guid actorId,
        Action<ClientSubmission> change,
        string action,
        string? reason,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.BeginTenantTransactionAsync(TenantId(), cancellationToken);

        var submission = await db.ClientSubmissions
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "The submission does not exist.");

        if (action is "accept" or "reject"
            && !await CanRespondAsync(actorId, submission.OrganizationId, cancellationToken))
        {
            throw new DomainException(
                ErrorCodes.Forbidden,
                "Only the client of the submission answers it.",
                "organizationId");
        }

        var before = ClientSubmission.WordOf(submission.Status);
        change(submission);

        await audit.WriteAsync(
            entity: "client_submission",
            entityId: submission.Id,
            action: action,
            before: new { status = before },
            after: new { status = ClientSubmission.WordOf(submission.Status) },
            reason: string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            cancellationToken);

        var organizationName = await db.Organizations.AsNoTracking()
            .Where(row => row.Id == submission.OrganizationId)
            .Select(row => row.Name)
            .SingleAsync(cancellationToken);

        var template = action switch
        {
            "accept" => NotificationKeys.ClientSubmissionAccepted,
            "reject" => NotificationKeys.ClientSubmissionRejected,
            _ => NotificationKeys.ClientSubmissionWithdrawn,
        };

        if (action == "withdraw")
        {
            var clientEmails = await ClientEmailsAsync(submission.OrganizationId, cancellationToken);

            await notifier.QueueAsync(
                clientEmails.Select(email => new RequestNotification(
                    template, email, submission.ApplicationId)).ToList(),
                cancellationToken);
        }
        else
        {
            var sentBy = await db.UserAccounts.AsNoTracking()
                .Where(user => user.Id == submission.SentBy)
                .Select(user => user.Email)
                .SingleOrDefaultAsync(cancellationToken);

            await notifier.QueueAsync(
                [new RequestNotification(template, sentBy ?? string.Empty, submission.ApplicationId)],
                cancellationToken);
        }

        var names = await NamesAsync(submission.ApplicationId, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return View(submission, names.CandidateId, names.CandidateName, names.VacancyTitle, organizationName);
    }

    private async Task<IReadOnlyList<string>> ClientEmailsAsync(
        Guid organizationId, CancellationToken cancellationToken) =>
        await (
            from membership in db.OrganizationMemberships.AsNoTracking()
            join user in db.UserAccounts.AsNoTracking() on membership.UserId equals user.Id
            where membership.OrganizationId == organizationId && membership.Active && user.Active
            select user.Email).Distinct().ToListAsync(cancellationToken);

    private async Task<bool> CanRespondAsync(
        Guid actorId, Guid organizationId, CancellationToken cancellationToken)
    {
        var administrator = await (
            from userRole in db.UserRoles.AsNoTracking()
            join role in db.Roles.AsNoTracking() on userRole.RoleId equals role.Id
            where userRole.UserId == actorId && role.Key == Domain.Iam.RoleKeys.Administrator
            select role.Id).AnyAsync(cancellationToken);

        if (administrator)
        {
            return true;
        }

        return await db.OrganizationMemberships.AsNoTracking()
            .AnyAsync(
                row => row.UserId == actorId
                    && row.OrganizationId == organizationId
                    && row.Active,
                cancellationToken);
    }

    private async Task<(Guid CandidateId, string CandidateName, string VacancyTitle)> NamesAsync(
        Guid applicationId, CancellationToken cancellationToken)
    {
        var row = await (
            from application in db.Applications.AsNoTracking()
            join candidate in db.Candidates.AsNoTracking() on application.CandidateId equals candidate.Id
            join vacancy in db.Vacancies.AsNoTracking() on application.VacancyId equals vacancy.Id
            where application.Id == applicationId
            select new { application.CandidateId, CandidateName = candidate.FullName, Vacancy = vacancy })
            .SingleAsync(cancellationToken);

        return (row.CandidateId, row.CandidateName, row.Vacancy.TemplateSnapshot.Name);
    }

    private static ClientSubmissionView View(
        ClientSubmission submission,
        Guid candidateId,
        string candidateName,
        string vacancyTitle,
        string organizationName) => new(
        submission.Id,
        submission.ApplicationId,
        candidateId,
        candidateName,
        vacancyTitle,
        submission.OrganizationId,
        organizationName,
        ClientSubmission.WordOf(submission.Status),
        submission.Reason,
        submission.SentAt,
        submission.RespondedAt);

    private Guid TenantId() =>
        currentTenant.TenantId
        ?? throw new InvalidOperationException("A submission lives inside a tenant; none is bound.");
}
