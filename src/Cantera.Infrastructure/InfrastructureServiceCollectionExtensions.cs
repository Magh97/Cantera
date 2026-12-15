using Cantera.Application.Abstractions;
using Npgsql;
using Cantera.Application.Health;
using Cantera.Application.Org;
using Cantera.Application.Iam.Users;
using Cantera.Application.Iam.Invitations;
using Cantera.Application.Org.Chart;
using Cantera.Application.Org.Employees;
using Cantera.Application.Org.Organizations;
using Cantera.Application.Org.Calendar;
using Cantera.Application.Clients;
using Cantera.Infrastructure.Clients;
using Cantera.Application.Org.Import;
using Cantera.Application.Requests;
using Cantera.Application.Storage;
using Cantera.Application.Intakes;
using Cantera.Infrastructure.Intakes;
using Cantera.Application.Mailboxes;
using Cantera.Infrastructure.Mail;
using Cantera.Application.Questionnaires;
using Cantera.Infrastructure.Questionnaires;
using Cantera.Application.Candidates;
using Cantera.Infrastructure.Candidates;
using Cantera.Infrastructure.Health;
using Cantera.Application.Pipeline;
using Cantera.Infrastructure.Pipeline;
using Cantera.Infrastructure.Exports;
using Cantera.Infrastructure.Reports;
using Cantera.Application.Interviews;
using Cantera.Infrastructure.Interviews;
using Cantera.Application.Offers;
using Cantera.Infrastructure.Offers;using Cantera.Application.Contracts;
using Cantera.Infrastructure.Contracts;
using Cantera.Infrastructure.Requests;
using Cantera.Infrastructure.Vacancies;
using Cantera.Application.Catalogs.Documents;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Catalogs.Templates;
using Cantera.Application.Tenancy;
using Cantera.Application.Licensing;
using Cantera.Infrastructure.Licensing;
using Cantera.Application.Vacancies;
using Cantera.Infrastructure.Audit;
using Cantera.Infrastructure.Catalogs;
using Cantera.Infrastructure.Tenancy;
using Cantera.Application.Mfa;
using Cantera.Application.Iam.Oidc;
using Cantera.Application.Iam;
using Cantera.Infrastructure.Iam;
using Cantera.Infrastructure.Identity;
using Cantera.Application.Notifications;
using Cantera.Application.Exports;
using Cantera.Application.Audit;
using Cantera.Application.Reports;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Org;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Security;
using Cantera.Infrastructure.Storage;
using Cantera.Infrastructure.System;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cantera.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers persistence and identity. The connection string is read once per tenant
    /// scope; secrets stay in <c>tenant_setting</c> and never in appsettings (STACK.md).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

        // S-11. Keep the pool below PostgreSQL max_connections (100 by default) with room for the
        // worker, backups and maintenance sessions. Database:MaxPoolSize overrides the ceiling.
        var poolSize = int.TryParse(configuration["Database:MaxPoolSize"], out var configuredPool)
            && configuredPool > 0
                ? configuredPool
                : 40;
        var connectionBuilder = new NpgsqlConnectionStringBuilder(connectionString);
        connectionBuilder.MaxPoolSize = poolSize;

        services.AddSingleton(configuration);
        services.AddDbContext<CanteraDbContext>(options => options.UseNpgsql(connectionBuilder.ConnectionString));
        services.AddScoped<CurrentTenant>();
        services.AddScoped<ICurrentTenant>(provider => provider.GetRequiredService<CurrentTenant>());
        services.AddScoped<ITenantBinder>(provider => provider.GetRequiredService<CurrentTenant>());

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPasswordHasher, Argon2PasswordHasher>();
        services.AddSingleton<ISessionTokens, JwtSessionTokens>();
        services.AddSingleton<OidcEndpointPolicy>();
        services.AddSingleton<IOidcProvider>(provider => new OidcProvider(
            provider.GetRequiredService<OidcEndpointPolicy>()));
        services.AddScoped<IOidcLoginStore, EfOidcLoginStore>();
        services.AddSingleton<IMfaPolicy, ConfigurationMfaPolicy>();
        services.AddSingleton<ITotp, Totp>();
        services.AddScoped<IIdentityGateway, EfIdentityGateway>();
        services.AddScoped<IInvitationStore, EfInvitationStore>();
        services.AddScoped<ISessionStore, EfSessionStore>();
        services.AddScoped<IIdentityDirectory, EfIdentityDirectory>();
        services.AddScoped<IUnitDirectory, EfUnitDirectory>();
        services.AddScoped<IPositionDirectory, EfPositionDirectory>();
        services.AddScoped<IEmployeeDirectory, EfEmployeeDirectory>();
        services.AddScoped<IChartDirectory, EfChartDirectory>();
        services.AddScoped<IOrganizationScope, EfOrganizationScope>();
        services.AddScoped<IOrganizationImporter, EfOrganizationImporter>();
        services.AddScoped<IUserDirectory, EfUserDirectory>();
        services.AddScoped<IAuditContext, SystemAuditContext>();
        services.AddScoped<IAuditWriter, EfAuditWriter>();
        services.AddScoped<IProcessEventWriter, EfProcessEventWriter>();
        services.AddScoped<IProcessEventDirectory, EfProcessEventDirectory>();
        services.AddScoped<IAuditDirectory, EfAuditDirectory>();
        services.AddScoped<IAdminApprovalDirectory, EfAdminApprovalDirectory>();
        services.AddSingleton<IAuditDigestSigner>(_ =>
        {
            var key = configuration["Secrets:Key"]
                ?? configuration["Auth:SigningKey"]
                ?? throw new InvalidOperationException("Secrets:Key or Auth:SigningKey is required.");

            var previous = (configuration["Secrets:PreviousKeys"] ?? string.Empty)
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return new HmacAuditDigestSigner(key, previous);
        });
        services.AddScoped<IAuditDigestJob>(provider => new EfAuditDigestJob(
            provider.GetRequiredService<CanteraDbContext>(),
            provider.GetRequiredService<ICurrentTenant>(),
            provider.GetRequiredService<IClock>(),
            provider.GetRequiredService<IAuditDigestSigner>(),
            configuration["Storage:Root"]));
        services.AddScoped<ITemplateDirectory, EfTemplateDirectory>();
        services.AddScoped<IPublicationDirectory, EfPublicationDirectory>();
        services.AddScoped<IDocumentDirectory, EfDocumentDirectory>();
        services.AddScoped<ITenantSettings, EfTenantSettings>();
        services.AddScoped<ITenantContext, HostlessTenantContext>();
        services.AddScoped<ITenantResolver, EfTenantResolver>();
        services.AddScoped<ITenantProvisioner, EfTenantProvisioner>();
        services.AddScoped<ITenantLifecycle, EfTenantLifecycle>();
        services.AddSingleton<FileLicenseStatusReader>();
        services.AddSingleton<ILicenseStatusReader>(provider => provider.GetRequiredService<FileLicenseStatusReader>());
        services.AddScoped<ILicenseActivationStore, EfLicenseActivationStore>();
        services.AddScoped<IRequestDirectory, EfRequestDirectory>();
        services.AddScoped<Cantera.Application.Search.ISearchDirectory, Cantera.Infrastructure.Search.EfSearchDirectory>();
        services.AddScoped<IRequestApproverDirectory, EfRequestApproverDirectory>();
        services.AddScoped<IRequestApproverAdminDirectory, EfRequestApproverDirectory>();
        services.AddScoped<RequestSendService>();
        services.AddScoped<ApprovalChainResolver>();
        services.AddScoped<IAssignmentDirectory, EfAssignmentDirectory>();
        services.AddScoped<INotifier, EfNotifier>();
        services.AddScoped<INotificationTemplateDirectory, EfNotificationTemplateDirectory>();
        services.AddScoped<ISmtpMailer, MailKitSmtpMailer>();
        services.AddScoped<INotificationOutbox, EfNotificationOutbox>();
        services.AddScoped<INotificationValues, EfNotificationValues>();
        services.AddSingleton<ISecretProtector>(_ =>
        {
            var key = configuration["Secrets:Key"]
                ?? configuration["Auth:SigningKey"]
                ?? throw new InvalidOperationException("Secrets:Key or Auth:SigningKey is required.");

            var previous = (configuration["Secrets:PreviousKeys"] ?? string.Empty)
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return new AesSecretProtector(key, previous);
        });
        services.AddSingleton<IFileCipher>(_ =>
        {
            var key = configuration["Secrets:Key"]
                ?? configuration["Auth:SigningKey"]
                ?? throw new InvalidOperationException("Secrets:Key or Auth:SigningKey is required.");

            var previous = (configuration["Secrets:PreviousKeys"] ?? string.Empty)
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return new AesFileCipher(key, previous);
        });
        // G1. Optional malware scan for uploads. Disabled by default (no extra service); when
        // enabled, ClamAV answers over INSTREAM and an unreachable scanner fails the upload closed.
        services.AddSingleton<IUploadScanner>(_ =>
        {
            if (!bool.TryParse(configuration["Antivirus:Enabled"], out var enabled) || !enabled)
            {
                return new NoOpUploadScanner();
            }

            var host = configuration["Antivirus:Host"];
            var port = int.TryParse(configuration["Antivirus:Port"], out var configuredPort)
                ? configuredPort
                : 3310;
            var timeout = int.TryParse(configuration["Antivirus:TimeoutSeconds"], out var seconds) && seconds > 0
                ? TimeSpan.FromSeconds(seconds)
                : TimeSpan.FromSeconds(10);

            return new Cantera.Infrastructure.Storage.ClamAvUploadScanner(host, port, timeout);
        });
        services.AddSingleton<ISensitiveData>(provider =>
        {
            var key = configuration["Secrets:Key"]
                ?? configuration["Auth:SigningKey"]
                ?? throw new InvalidOperationException("Secrets:Key or Auth:SigningKey is required.");

            var previous = (configuration["Secrets:PreviousKeys"] ?? string.Empty)
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return new SensitiveData(
                provider.GetRequiredService<ISecretProtector>(),
                key,
                previous);
        });
        services.AddScoped<IVacancyDirectory, EfVacancyDirectory>();
        services.AddScoped<IPublicationLog, EfVacancyDirectory>();
        services.AddScoped<IIntakeDirectory, EfIntakeDirectory>();
        services.AddScoped<ICandidateDirectory, EfCandidateDirectory>();
        services.AddScoped<ICandidateProfileDirectory, EfCandidateProfileDirectory>();
        services.AddScoped<ICandidatePortalIdentityDirectory, EfCandidatePortalIdentityDirectory>();
        services.AddScoped<IPortalRecordDirectory, EfPortalRecordDirectory>();
        services.AddScoped<ICandidatePhotoDirectory, EfCandidatePhotoDirectory>();
        services.AddScoped<ICandidateDocumentDirectory, EfCandidateDocumentDirectory>();
        services.AddScoped<IHealthQuestionnaireDirectory, EfHealthQuestionnaireDirectory>();
        services.AddScoped<IHealthRuleDirectory, EfHealthRuleDirectory>();
        services.AddScoped<IHealthRecordDirectory, EfHealthRecordDirectory>();
        services.AddScoped<IHealthProcedureDirectory, EfHealthProcedureDirectory>();
        services.AddScoped<IHealthAccessLogDirectory, EfHealthAccessLogDirectory>();
        services.AddScoped<IHealthDashboardDirectory, EfHealthDashboardDirectory>();
        services.AddScoped<IFinalistDirectory, EfFinalistDirectory>();
        services.AddScoped<IFinalistChecklistDirectory, EfFinalistChecklistDirectory>();
        services.AddScoped<IContractTemplateDirectory, EfContractTemplateDirectory>();
        services.AddScoped<ISigningAppointmentDirectory, EfSigningAppointmentDirectory>();
        services.AddScoped<IPortalContractDirectory, EfPortalContractDirectory>();
        services.AddScoped<ICloseScheduledEmployeesJob, EfCloseScheduledEmployeesJob>();
        services.AddScoped<ITerminationScheduleDirectory, EfTerminationScheduleDirectory>();
        services.AddScoped<IInAppNotificationDirectory, EfInAppNotificationDirectory>();
        services.AddScoped<INotificationEventDirectory, EfNotificationEventDirectory>();
        services.AddScoped<IPurgeNotificationsJob, EfPurgeNotificationsJob>();
        services.AddScoped<IBusinessCalendarDirectory, EfBusinessCalendarDirectory>();
        services.AddScoped<IWorkingDays, EfWorkingDays>();
        services.AddScoped<ITimeMetricsDirectory, EfTimeMetricsDirectory>();
        services.AddScoped<ITimeMetricsExport, EfTimeMetricsExport>();
        services.AddScoped<IAgingAlertsJob, EfAgingAlertsJob>();
        services.AddScoped<Cantera.Application.Audit.IProcessEventBackfill, EfProcessEventBackfill>();
        services.AddScoped<IClientSubmissionDirectory, EfClientSubmissionDirectory>();
        services.AddScoped<IPlacementDirectory, EfPlacementDirectory>();
        services.AddScoped<IClientProfileDirectory>(provider =>
            (EfPlacementDirectory)provider.GetRequiredService<IPlacementDirectory>());
        services.AddScoped<IClientReportDirectory>(provider =>
            (EfPlacementDirectory)provider.GetRequiredService<IPlacementDirectory>());
        services.AddScoped<IClientUserDirectory, EfClientUserDirectory>();
        services.AddScoped<IClientReportExport, EfClientReportExport>();
        services.AddScoped<IHealthExportDirectory, EfHealthExportDirectory>();
        services.AddSingleton<IPortalAccessLink, PortalAccessLink>();
        services.AddScoped<ICandidateEraser, EfCandidateEraser>();
        services.AddScoped<IRetentionSweepJob, EfRetentionSweepJob>();
        services.AddScoped<IQuestionnaireDirectory, EfQuestionnaireDirectory>();
        services.AddScoped<IVacancyQuestionnaireDirectory, EfVacancyQuestionnaireDirectory>();
        services.AddScoped<IApplicationDecisionDirectory, EfApplicationDecisionDirectory>();
        services.AddScoped<IVacancyPipelineDirectory, EfVacancyPipelineDirectory>();
        services.AddScoped<IInterviewDirectory, EfInterviewDirectory>();
        services.AddScoped<IInterviewStageDirectory, EfInterviewStageDirectory>();
        services.AddScoped<IOfferDirectory, EfOfferDirectory>();
        services.AddScoped<IExpireOffersJob, EfExpireOffersJob>();
        services.AddScoped<ISendScheduledRequestsJob, EfSendScheduledRequestsJob>();
        services.AddScoped<IReportDirectory, EfReportDirectory>();
        services.AddScoped<IStageDirectory, EfStageDirectory>();
        services.AddScoped<ITenantExport, EfTenantExport>();
        services.AddScoped<IDocumentChecklistDirectory, EfDocumentChecklistDirectory>();
        services.AddScoped<IHiringDocumentDirectory, EfDocumentChecklistDirectory>();
        services.AddScoped<IContractDirectory, EfContractDirectory>();
        services.AddSingleton<IMailbox, ImapMailbox>();
        services.AddSingleton<IMailboxAccountProvider, ConfiguredMailboxAccount>();
        services.AddScoped<IStorageQuota, EfStorageQuota>();
    services.AddScoped<IStorage>(provider => new LocalFileStorage(
        configuration["Storage:Root"],
        provider.GetRequiredService<ICurrentTenant>(),
        provider.GetRequiredService<IStorageQuota>(),
        provider.GetRequiredService<IFileCipher>(),
        provider.GetRequiredService<IUploadScanner>()));
        services.AddScoped<SystemProbe>();

        return services;
    }
}







