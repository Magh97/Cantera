using System.Text.RegularExpressions;
using Cantera.Application.Abstractions;
using Cantera.Application.Catalogs.Documents;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Catalogs.Rejections;
using Cantera.Application.Health;
using Cantera.Application.Iam;
using Cantera.Application.Interviews;
using Cantera.Application.Notifications;
using Cantera.Application.Pipeline;
using Cantera.Application.Tenancy;
using Cantera.Domain.Catalogs;
using Cantera.Domain.Common;
using Cantera.Domain.Iam;
using Cantera.Domain.Interviews;
using Cantera.Domain.Notifications;
using Cantera.Domain.Pipeline;
using Cantera.Domain.Tenancy;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Tenancy;

/// <summary>
/// TEN-07. One call creates a hosted tenant: its catalogues, its five roles, its first
/// administrator, its hostname and the storage prefix it will upload into. The slug and the host
/// are checked before the write, so a repeated provisioning is a conflict and never touches the
/// tenant the first call created.
/// </summary>
public sealed partial class EfTenantProvisioner(
    CanteraDbContext db,
    IPasswordHasher hasher,
    IConfiguration configuration) : ITenantProvisioner
{
    public async Task<TenantProvisionResult> ProvisionAsync(
        TenantProvisionRequest request,
        CancellationToken cancellationToken)
    {
        var slug = (request.Slug ?? string.Empty).Trim().ToLowerInvariant();
        var host = NormalizeHost(request.Host);
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();

        if (!SlugPattern().IsMatch(slug) || slug.Length is < 2 or > 40)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The slug is 2 to 40 lowercase letters, digits or hyphens.",
                field: "slug");
        }

        if (email.Length == 0 || string.IsNullOrWhiteSpace(request.Password))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The administrator email and password are required.",
                field: email.Length == 0 ? "email" : "password");
        }

        if (host is not null && !HostPattern().IsMatch(host))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The host is a lowercased hostname without a scheme or port.",
                field: "host");
        }

        await EnsureFreeAsync(slug, host, cancellationToken);

        var tenant = new Tenant
        {
            Slug = slug,
            LegalName = string.IsNullOrWhiteSpace(request.LegalName) ? slug : request.LegalName.Trim(),
        };

        var administrator = new UserAccount
        {
            TenantId = tenant.Id,
            Email = email,
            FullName = string.IsNullOrWhiteSpace(request.FullName) ? "Administrador" : request.FullName.Trim(),
            PasswordHash = await hasher.HashAsync(request.Password, cancellationToken),
        };

        var roles = RoleCatalog.FixedRoles
            .Select(role => new Role { TenantId = tenant.Id, Key = role.Key, Name = role.Name, Fixed = true })
            .ToList();

        await using var transaction = await db.BeginTenantTransactionAsync(tenant.Id, cancellationToken);

        db.Tenants.Add(tenant);
        db.UserAccounts.Add(administrator);
        db.Roles.AddRange(roles);

        db.PublicationChannels.AddRange(PublicationCatalog.FixedChannels
            .Select(channel => new PublicationChannel
            {
                TenantId = tenant.Id,
                Key = channel.Key,
                Name = channel.Name,
                IsBuiltin = true,
            }));

        db.DocumentTypes.AddRange(DocumentCatalog.FixedTypes
            .Select(type => new DocumentType
            {
                TenantId = tenant.Id,
                Key = type.Key,
                Name = type.Name,
                IsBuiltin = true,
            }));

        db.PipelineStages.AddRange(PipelineCatalog.StagesFor(tenant.Id));

        db.RejectionReasons.AddRange(RejectionCatalog.FixedReasons
            .Select(reason => new RejectionReason
            {
                TenantId = tenant.Id,
                Key = reason.Key,
                Name = reason.Name,
                Builtin = true,
            }));

        db.Competencies.AddRange(CompetencyCatalog.FixedCompetencies
            .Select(competency => new Competency
            {
                TenantId = tenant.Id,
                Key = competency.Key,
                Name = competency.Name,
                Weight = competency.Weight,
                Position = competency.Position,
            }));

        db.NotificationTemplates.AddRange(NotificationCatalog.FixedTemplates
            .Select(template => new NotificationTemplate
            {
                TenantId = tenant.Id,
                Key = template.Key,
                Locale = NotificationKeys.DefaultLocale,
                Subject = template.Subject,
                Body = template.Body,
            }));

        db.NotificationEvents.AddRange(NotificationEventCatalog.FixedEvents
            .Select(row => new Domain.Notifications.NotificationEvent
            {
                TenantId = tenant.Id,
                Key = row.Key,
                Label = row.Label,
                GroupName = row.Group,
                InApp = row.InApp,
                Email = row.Email,
                UpdatedAt = DateTimeOffset.UtcNow,
            }));

        var health = HealthCatalog.Default(tenant.Id, DateTimeOffset.UtcNow);
        db.HealthQuestionnaires.Add(health.Questionnaire);
        db.HealthQuestions.AddRange(health.Questions);
        db.HealthOptions.AddRange(health.Options);
        db.HealthRules.AddRange(health.Rules);

        if (host is not null)
        {
            db.TenantHosts.Add(new TenantHost
            {
                TenantId = tenant.Id,
                Host = host,
                CreatedAt = DateTimeOffset.UtcNow,
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        var administratorRole = roles.Single(role => role.Key == RoleKeys.Administrator);
        db.UserRoles.Add(new UserRole
        {
            TenantId = tenant.Id,
            UserId = administrator.Id,
            RoleId = administratorRole.Id,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "A tenant with that slug or host already exists.");
        }

        var prefix = $"tenants/{tenant.Id:N}/";
        var root = configuration["Storage:Root"];

        Directory.CreateDirectory(Path.GetFullPath(Path.Combine(
            string.IsNullOrWhiteSpace(root) ? Path.Combine(AppContext.BaseDirectory, "storage") : root,
            prefix.Replace('/', Path.DirectorySeparatorChar))));

        return new TenantProvisionResult(tenant.Id, tenant.Slug, host, prefix);
    }

    private async Task EnsureFreeAsync(string slug, string? host, CancellationToken cancellationToken)
    {
        await using var check = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"select set_config('app.tenant_slug', {slug}, true)", cancellationToken);

        if (await db.Tenants.AnyAsync(candidate => candidate.Slug == slug, cancellationToken))
        {
            throw new DomainException(
                ErrorCodes.Conflict,
                "A tenant with that slug already exists; provisioning never rewrites an existing tenant.",
                field: "slug");
        }

        if (host is not null)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"select set_config('app.host', {host}, true)", cancellationToken);

            if (await db.TenantHosts.AnyAsync(candidate => candidate.Host == host, cancellationToken))
            {
                throw new DomainException(
                    ErrorCodes.Conflict,
                    "That host already belongs to a tenant.",
                    field: "host");
            }
        }

        await check.CommitAsync(cancellationToken);
    }

    private static string? NormalizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }

        return host.Trim().TrimEnd('.').ToLowerInvariant();
    }

    [GeneratedRegex("^[a-z0-9]([a-z0-9-]*[a-z0-9])?$")]
    private static partial Regex SlugPattern();

    [GeneratedRegex("^[a-z0-9]([a-z0-9.-]*[a-z0-9])?\\.[a-z]{2,}$")]
    private static partial Regex HostPattern();
}
