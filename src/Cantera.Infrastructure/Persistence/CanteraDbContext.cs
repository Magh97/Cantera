using Cantera.Domain.Audit;
using Cantera.Domain.Candidates;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Clients;
using Cantera.Domain.Health;
using Cantera.Domain.Contracts;
using Cantera.Domain.Iam;
using Cantera.Domain.Interviews;
using Cantera.Domain.Notifications;
using Cantera.Domain.Offers;
using Cantera.Domain.Org;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Questionnaires;
using Cantera.Domain.Requests;
using Cantera.Domain.Tenancy;
using Cantera.Domain.Vacancies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cantera.Infrastructure.Persistence;

/// <summary>
/// The single context of the modular monolith. A handler uses it directly: no
/// repository over EF and no unit of work beyond the transaction (SCAFFOLD.md 5).
/// Tenant isolation is a database guarantee first (RLS) and an explicit filter
/// second (NFR-4.4); this context does not hide the query.
/// </summary>
public sealed class CanteraDbContext(DbContextOptions<CanteraDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantSetting> TenantSettings => Set<TenantSetting>();

    public DbSet<License> Licenses => Set<License>();

    public DbSet<TenantHost> TenantHosts => Set<TenantHost>();

    public DbSet<OidcLogin> OidcLogins => Set<OidcLogin>();

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<OrganizationMembership> OrganizationMemberships => Set<OrganizationMembership>();

    public DbSet<UserInvitation> UserInvitations => Set<UserInvitation>();

    public DbSet<RequestAssignment> RequestAssignments => Set<RequestAssignment>();

    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<AdminActionApproval> AdminActionApprovals => Set<AdminActionApproval>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    public DbSet<ProcessEvent> ProcessEvents => Set<ProcessEvent>();

    public DbSet<OrgUnit> OrgUnits => Set<OrgUnit>();

    public DbSet<Position> Positions => Set<Position>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<JobTemplate> JobTemplates => Set<JobTemplate>();

    public DbSet<PublicationChannel> PublicationChannels => Set<PublicationChannel>();

    public DbSet<PublicationTemplate> PublicationTemplates => Set<PublicationTemplate>();

    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();

    public DbSet<JobTemplateDocument> JobTemplateDocuments => Set<JobTemplateDocument>();

    public DbSet<HeadcountRequest> HeadcountRequests => Set<HeadcountRequest>();

    public DbSet<RequestApproval> RequestApprovals => Set<RequestApproval>();

    public DbSet<RequestApprover> RequestApprovers => Set<RequestApprover>();

    public DbSet<NotificationLog> NotificationLog => Set<NotificationLog>();

    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();

    public DbSet<Vacancy> Vacancies => Set<Vacancy>();

    public DbSet<VacancyChannel> VacancyChannels => Set<VacancyChannel>();

    public DbSet<PublicationRecord> PublicationRecords => Set<PublicationRecord>();

    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    public DbSet<Intake> Intakes => Set<Intake>();

    public DbSet<Candidate> Candidates => Set<Candidate>();

    public DbSet<CandidateProfile> CandidateProfiles => Set<CandidateProfile>();

    public DbSet<CandidatePortalIdentity> CandidatePortalIdentities => Set<CandidatePortalIdentity>();

    public DbSet<CandidateDocument> CandidateDocuments => Set<CandidateDocument>();

    public DbSet<Finalist> Finalists => Set<Finalist>();

    public DbSet<ContractTemplate> ContractTemplates => Set<ContractTemplate>();

    public DbSet<InAppNotification> InAppNotifications => Set<InAppNotification>();

    public DbSet<NotificationEvent> NotificationEvents => Set<NotificationEvent>();

    public DbSet<BusinessCalendar> BusinessCalendars => Set<BusinessCalendar>();

    public DbSet<BusinessHoliday> BusinessHolidays => Set<BusinessHoliday>();

    public DbSet<ClientSubmission> ClientSubmissions => Set<ClientSubmission>();

    public DbSet<Placement> Placements => Set<Placement>();

    public DbSet<ClientProfile> ClientProfiles => Set<ClientProfile>();

    public DbSet<SigningAppointment> SigningAppointments => Set<SigningAppointment>();

    public DbSet<HealthQuestionnaire> HealthQuestionnaires => Set<HealthQuestionnaire>();

    public DbSet<HealthQuestion> HealthQuestions => Set<HealthQuestion>();

    public DbSet<HealthOption> HealthOptions => Set<HealthOption>();

    public DbSet<HealthAnswer> HealthAnswers => Set<HealthAnswer>();

    public DbSet<HealthCondition> HealthConditions => Set<HealthCondition>();

    public DbSet<HealthRule> HealthRules => Set<HealthRule>();

    public DbSet<HealthProcedure> HealthProcedures => Set<HealthProcedure>();

    public DbSet<HealthProcedureLog> HealthProcedureLogs => Set<HealthProcedureLog>();

    public DbSet<HealthAccessLog> HealthAccessLogs => Set<HealthAccessLog>();

    public DbSet<CandidateConsent> CandidateConsents => Set<CandidateConsent>();

    public DbSet<CandidateEvent> CandidateEvents => Set<CandidateEvent>();

    public DbSet<PipelineStage> PipelineStages => Set<PipelineStage>();

    public DbSet<CandidateApplication> Applications => Set<CandidateApplication>();

    public DbSet<RejectionReason> RejectionReasons => Set<RejectionReason>();

    public DbSet<StageTransition> StageTransitions => Set<StageTransition>();

    public DbSet<Interview> Interviews => Set<Interview>();

    public DbSet<InterviewStage> InterviewStages => Set<InterviewStage>();

    public DbSet<InterviewProposal> InterviewProposals => Set<InterviewProposal>();

    public DbSet<InterviewPanel> InterviewPanels => Set<InterviewPanel>();

    public DbSet<InterviewFeedback> InterviewFeedbacks => Set<InterviewFeedback>();

    public DbSet<Competency> Competencies => Set<Competency>();

    public DbSet<InterviewHistory> InterviewHistories => Set<InterviewHistory>();

    public DbSet<Offer> Offers => Set<Offer>();

    public DbSet<Contract> Contracts => Set<Contract>();

    public DbSet<HiringDocument> HiringDocuments => Set<HiringDocument>();

    public DbSet<Questionnaire> Questionnaires => Set<Questionnaire>();

    public DbSet<QuestionnaireQuestion> QuestionnaireQuestions => Set<QuestionnaireQuestion>();

    public DbSet<QuestionnaireCondition> QuestionnaireConditions => Set<QuestionnaireCondition>();

    public DbSet<VacancyQuestionnaire> VacancyQuestionnaires => Set<VacancyQuestionnaire>();

    public DbSet<ScreeningDecision> ScreeningDecisions => Set<ScreeningDecision>();

    /// <summary>
    /// Opens a transaction and binds it to one tenant with <c>set_config(..., true)</c>,
    /// the <c>set local</c> equivalent. The binding dies with the transaction, so a
    /// connection returned to the pool without a tenant reads zero rows.
    /// </summary>
    public async Task<IDbContextTransaction> BeginTenantTransactionAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.tenant_id', {tenantId.ToString("D")}, true)",
            cancellationToken);
        return transaction;
    }

    /// <summary>
    /// Binds an already-resolved tenant to the current transaction. Authenticated requests
    /// carry the tenant in the signed token, so the id is known and no lookup is needed.
    /// </summary>
    public async Task BindTenantAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "A tenant is bound inside a transaction. Open one with BeginTenantTransactionAsync or Database.BeginTransactionAsync first.");
        }

        await Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.tenant_id', {tenantId.ToString("D")}, true)",
            cancellationToken);
    }

    /// <summary>
    /// Resolves the installation tenant by slug and binds it for the current transaction.
    /// Sign-in is the one operation that runs before a session exists, so it cannot read
    /// the tenant by id; a second policy on <c>tenant</c> allows exactly this lookup and
    /// nothing else. Call it inside a transaction.
    /// </summary>
    public async Task<Guid> BindTenantBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "A tenant is bound inside a transaction. Open one with BeginTenantTransactionAsync or Database.BeginTransactionAsync first.");
        }

        await Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.tenant_slug', {slug}, true)",
            cancellationToken);

        var tenantId = await Tenants
            .AsNoTracking()
            .Where(tenant => tenant.Slug == slug)
            .Select(tenant => (Guid?)tenant.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (tenantId is null)
        {
            throw new InvalidOperationException(
                $"No tenant has the slug '{slug}'. Check Tenant:Slug in the configuration.");
        }

        await Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.tenant_id', {tenantId.Value.ToString("D")}, true)",
            cancellationToken);

        return tenantId.Value;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CanteraDbContext).Assembly);

        // The search compares unaccented text through an IMMUTABLE wrapper so its GIN trigram
        // indexes can be used; the extension's own unaccent is STABLE and cannot be indexed.
        modelBuilder.HasDbFunction(
                typeof(CanteraDbFunctions).GetMethod(nameof(CanteraDbFunctions.Unaccent))!)
            .HasName("cantera_unaccent");
    }
}



