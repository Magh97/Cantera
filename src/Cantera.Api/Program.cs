using Cantera.Api.Endpoints;
using Cantera.Api.Middleware;
using Microsoft.AspNetCore.ResponseCompression;
using Cantera.Api.Security;
using Cantera.Application.Iam.Login;
using Cantera.Application.Iam.Logout;
using Cantera.Application.Iam.Profile;
using Cantera.Application.Iam.Refresh;
using Cantera.Api.Json;
using Cantera.Application.Abstractions;
using Cantera.Application.Health;
using Cantera.Application.Catalogs.Documents;
using Cantera.Application.Catalogs.Publications;
using Cantera.Application.Catalogs.Templates;
using Cantera.Application.Intakes;
using Cantera.Application.Candidates;
using Cantera.Application.Mailboxes;
using Cantera.Application.Interviews;
using Cantera.Application.Contracts;
using Cantera.Application.Offers;
using Cantera.Application.Notifications;
using Cantera.Application.Audit;
using Cantera.Application.Exports;
using Cantera.Application.Reports;
using Cantera.Application.Pipeline;
using Cantera.Application.Questionnaires;
using Cantera.Application.Tenancy;
using Cantera.Application.Licensing;
using Cantera.Application.Mfa;
using Cantera.Application.Iam.Oidc;
using Cantera.Application.Iam;
using Cantera.Application.Iam.Invitations;
using Cantera.Application.Operations;
using Cantera.Application.Iam.Users;
using Cantera.Application.Clients;
using Cantera.Application.Org.Calendar;
using Cantera.Application.Org.Chart;
using Cantera.Application.Org.Employees;
using Cantera.Application.Org.Import;
using Cantera.Application.Org.Organizations;
using Cantera.Application.Org.Positions;
using Cantera.Application.Org.Units;
using Cantera.Application.Requests;
using Cantera.Application.Vacancies;
using Cantera.Infrastructure;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.System;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.IdentityModel.Tokens;
using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// T-145. When the Service Control Manager starts the binary, answer its start/stop protocol;
// running from the console or the test host is unchanged.
builder.Host.UseWindowsService(options => options.ServiceName = "Cantera");

// NFR-6.3: one JSON object per line, with the scope that carries the correlation id.
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});

builder.Services.AddInfrastructure(builder.Configuration);

// NFR-8.4: behind a reverse proxy the public host and scheme arrive in X-Forwarded-*. Only the
// proxies named in ForwardedHeaders:KnownProxies are trusted, and the framework already trusts
// loopback, so a direct client cannot spoof the tenant host with a header. Add the proxy address
// (for example the container gateway) when the proxy is not on the same host.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedHost;

    foreach (var value in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
    {
        if (IPAddress.TryParse(value, out var proxy))
        {
            options.KnownProxies.Add(proxy);
        }
    }
});

// The SPA ships one 700 KB bundle and the API answers JSON: both travel compressed. The app is
// HTTPS-only in production, so EnableForHttps is required; the BREACH risk is a reflected secret
// inside a compressed response, which this surface does not do.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
    [
        "text/javascript",
        "application/javascript",
        "image/svg+xml",
        "application/manifest+json",
    ]);
});
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

// S-11. Body ceiling for the multipart upload endpoints: the file rules cap documents at 15 MB
// and photos at 5 MB; this leaves room for the multipart envelope without letting an anonymous
// client stream an unbounded body to the process.
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 20 * 1024 * 1024;
    options.ValueLengthLimit = 1_000_000;
});

// NFR-4.1 and the login surface: one window per address for the anonymous auth endpoints.
// The account lockout still protects one account; this protects the endpoint from a script
// trying many accounts from one place. The limit is generous because a browser retries a
// failed session and the suite signs in often. S-11 adds per-user windows for the expensive
// authenticated families (search, reports, exports and uploads).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    var permitLimit = builder.Configuration.GetValue("Auth:RateLimit:PermitLimit", 120);
    var window = TimeSpan.FromSeconds(builder.Configuration.GetValue("Auth:RateLimit:WindowSeconds", 60));
    var authenticatedWindow = TimeSpan.FromSeconds(builder.Configuration.GetValue("RateLimit:WindowSeconds", 60));

    options.AddPolicy("auth", context =>
    {
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,
            QueueLimit = 0,
            AutoReplenishment = true,
        });
    });

    // V2-014. The portal sign-in guesses a second factor; its window is narrower than the
    // password login and configurable on its own.
    var portalPermitLimit = builder.Configuration.GetValue("Portal:RateLimit:PermitLimit", 20);

    options.AddPolicy("portal", context =>
    {
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = portalPermitLimit,
            Window = window,
            QueueLimit = 0,
            AutoReplenishment = true,
        });
    });

    void AddUserPolicy(string name, string setting, int fallback)
    {
        var limit = builder.Configuration.GetValue(setting, fallback);

        options.AddPolicy(name, context =>
        {
            // The limiter runs after authentication, so an internal bearer is partitioned by its
            // account; a portal bearer without an account falls back to the client address.
            var key = context.User.FindFirst("sub")?.Value
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "unknown";

            return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = authenticatedWindow,
                QueueLimit = 0,
                AutoReplenishment = true,
            });
        });
    }

    AddUserPolicy("search", "RateLimit:Search:PermitLimit", 120);
    AddUserPolicy("reports", "RateLimit:Reports:PermitLimit", 60);
    AddUserPolicy("exports", "RateLimit:Exports:PermitLimit", 30);
    AddUserPolicy("uploads", "RateLimit:Uploads:PermitLimit", 30);

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new
            {
                code = "RATE_LIMITED",
                message = "Too many requests. Try again shortly.",
                correlationId = context.HttpContext.TraceIdentifier,
            },
            cancellationToken);
    };
});
builder.Services.AddScoped<LoginHandler>();
builder.Services.AddScoped<RefreshSessionHandler>();
builder.Services.AddScoped<AcceptInvitationHandler>();
builder.Services.AddScoped<LogoutHandler>();
builder.Services.AddScoped<ChangePasswordHandler>();
builder.Services.AddScoped<CurrentSession>();
builder.Services.AddScoped<CurrentPortalSession>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddScoped<IAuditContext, HttpAuditContext>();
builder.Services.AddScoped<ListUnitsHandler>();
builder.Services.AddScoped<CreateUnitHandler>();
builder.Services.AddScoped<UpdateUnitHandler>();
builder.Services.AddScoped<ListPositionsHandler>();
builder.Services.AddScoped<CreatePositionHandler>();
builder.Services.AddScoped<UpdatePositionHandler>();
builder.Services.AddScoped<ListEmployeesHandler>();
builder.Services.AddScoped<GetEmployeeHandler>();
builder.Services.AddScoped<CreateEmployeeHandler>();
builder.Services.AddScoped<UpdateEmployeeHandler>();
builder.Services.AddScoped<TerminateEmployeeHandler>();
builder.Services.AddScoped<ImportRosterHandler>();
builder.Services.AddScoped<UserAdministrationHandlers>();
builder.Services.AddScoped<AdminApprovalHandlers>();
builder.Services.AddScoped<TemplateHandlers>();
builder.Services.AddScoped<PublicationHandlers>();
builder.Services.AddScoped<DocumentHandlers>();
builder.Services.AddScoped<NotificationTemplateHandlers>();
builder.Services.AddScoped<NotificationQueueHandlers>();
builder.Services.AddScoped<SmtpTestHandler>();
builder.Services.AddScoped<ReportHandlers>();
builder.Services.AddScoped<StageHandlers>();
builder.Services.AddScoped<ExportHandler>();
builder.Services.AddScoped<AuditHandlers>();
builder.Services.AddScoped<SettingsHandlers>();
builder.Services.AddScoped<ActivateLicenseHandler>();
builder.Services.AddScoped<EnrollMfaHandler>();
builder.Services.AddScoped<ConfirmMfaHandler>();
builder.Services.AddScoped<VerifyMfaHandler>();
builder.Services.AddScoped<AnonymousTenant>();
builder.Services.AddScoped<OidcStatusHandler>();
builder.Services.AddScoped<StartOidcHandler>();
builder.Services.AddScoped<CompleteOidcHandler>();
builder.Services.AddScoped<ExchangeOidcHandler>();
builder.Services.AddScoped<ChartHandlers>();
builder.Services.AddScoped<OrganizationScopeContext>();
builder.Services.AddScoped<OrganizationImportHandler>();
builder.Services.AddScoped<CreateRequestHandler>();
builder.Services.AddScoped<AssignRequestHandler>();
builder.Services.AddScoped<ReadAssignmentHandler>();
builder.Services.AddScoped<AssignmentQueueHandlers>();
builder.Services.AddScoped<RequestTimelineHandler>();
builder.Services.AddScoped<SubmitRequestHandler>();
builder.Services.AddScoped<RequestSendService>();
builder.Services.AddScoped<CancelScheduleHandler>();
builder.Services.AddScoped<DecideRequestHandler>();
builder.Services.AddScoped<CancelRequestHandler>();
builder.Services.AddScoped<GetRequestHandler>();
builder.Services.AddScoped<ListRequestsHandler>();
builder.Services.AddScoped<ListRequestApproversHandler>();
builder.Services.AddScoped<ListApproverAccountsHandler>();
builder.Services.AddScoped<CreateRequestApproverHandler>();
builder.Services.AddScoped<UpdateRequestApproverHandler>();
builder.Services.AddScoped<DeactivateRequestApproverHandler>();
builder.Services.AddScoped<CreateVacancyHandler>();
builder.Services.AddScoped<SelectChannelHandler>();
builder.Services.AddScoped<RecordPublicationHandler>();
builder.Services.AddScoped<PauseVacancyHandler>();
builder.Services.AddScoped<CloseVacancyHandler>();
builder.Services.AddScoped<UpdateVacancyHandler>();
builder.Services.AddScoped<VacancyQueries>();
builder.Services.AddScoped<Cantera.Application.Search.SearchQueries>();
builder.Services.AddScoped<ApprovalChainResolver>();
builder.Services.AddScoped<UploadIntakeHandler>();
builder.Services.AddScoped<SyncMailboxHandler>();
builder.Services.AddScoped<IntakeRoutingHandlers>();
builder.Services.AddScoped<IntakeQueries>();
builder.Services.AddScoped<CreateCandidateHandler>();
builder.Services.AddScoped<CandidateQueries>();
builder.Services.AddScoped<UpdateCandidateHandler>();
builder.Services.AddScoped<MergeCandidatesHandler>();
builder.Services.AddScoped<EraseCandidateHandler>();
builder.Services.AddScoped<PortalAuthHandler>();
builder.Services.AddScoped<ReadPortalRecordHandler>();
builder.Services.AddScoped<ReadPortalProgressHandler>();
builder.Services.AddScoped<ReadCandidateRecordHandler>();
builder.Services.AddScoped<SavePortalRecordHandler>();
builder.Services.AddScoped<UploadCandidatePhotoHandler>();
builder.Services.AddScoped<ReadCandidatePhotoHandler>();
builder.Services.AddScoped<UploadCandidateDocumentHandler>();
builder.Services.AddScoped<ReadCandidateDocumentsHandler>();
builder.Services.AddScoped<ReviewCandidateDocumentHandler>();
builder.Services.AddScoped<ReadPortalDocumentsHandler>();
builder.Services.AddScoped<ReadPortalHealthHandler>();
builder.Services.AddScoped<SavePortalHealthHandler>();
builder.Services.AddScoped<ReadCandidateHealthHandler>();
builder.Services.AddScoped<ListHealthProceduresHandler>();
builder.Services.AddScoped<ReadHealthProcedureHandler>();
builder.Services.AddScoped<UpdateHealthProcedureHandler>();
builder.Services.AddScoped<AttendHealthProcedureHandler>();
builder.Services.AddScoped<ReadHealthAccessLogHandler>();
builder.Services.AddScoped<ReadHealthDashboardHandler>();
builder.Services.AddScoped<ReadFinalistHandler>();
builder.Services.AddScoped<ProposeFinalistHandler>();
builder.Services.AddScoped<ConfirmFinalistHandler>();
builder.Services.AddScoped<ValidateFinalistHandler>();
builder.Services.AddScoped<RejectFinalistHandler>();
builder.Services.AddScoped<ReadFinalistChecklistHandler>();
builder.Services.AddScoped<ContractTemplateHandlers>();
builder.Services.AddScoped<SigningAppointmentHandlers>();
builder.Services.AddScoped<ReadPortalContractHandler>();
builder.Services.AddScoped<TerminationScheduleHandlers>();
builder.Services.AddScoped<InAppNotificationHandlers>();
builder.Services.AddScoped<NotificationEventHandlers>();
builder.Services.AddScoped<BusinessCalendarHandlers>();
builder.Services.AddScoped<ClientSubmissionHandlers>();
builder.Services.AddScoped<PlacementHandlers>();
builder.Services.AddScoped<ClientProfileHandlers>();
builder.Services.AddScoped<ClientReportHandlers>();
builder.Services.AddScoped<ClientUserHandlers>();
builder.Services.AddScoped<ExportHealthHandler>();
builder.Services.AddScoped<SendPortalAccessHandler>();
builder.Services.AddScoped<QuestionnaireHandlers>();
builder.Services.AddScoped<VacancyQuestionnaireHandlers>();
builder.Services.AddScoped<ScreenApplicationHandler>();
builder.Services.AddScoped<RejectApplicationHandler>();
builder.Services.AddScoped<MoveApplicationHandler>();
builder.Services.AddScoped<ReopenApplicationHandler>();
builder.Services.AddScoped<BulkRejectHandler>();
builder.Services.AddScoped<InterviewHandlers>();
builder.Services.AddScoped<InterviewEvaluatorResolver>();
builder.Services.AddScoped<ListInterviewStagesHandler>();
builder.Services.AddScoped<CreateInterviewStageHandler>();
builder.Services.AddScoped<UpdateInterviewStageHandler>();
builder.Services.AddScoped<DeactivateInterviewStageHandler>();builder.Services.AddScoped<CreateOfferHandler>();
builder.Services.AddScoped<ReadOfferHandler>();
builder.Services.AddScoped<ReadOfferByIdHandler>();
builder.Services.AddScoped<ExtendOfferHandler>();
builder.Services.AddScoped<RespondOfferHandler>();
builder.Services.AddScoped<OfferLetterHandler>();
builder.Services.AddScoped<DocumentChecklistQueries>();
builder.Services.AddScoped<UploadHiringDocumentHandler>();
builder.Services.AddScoped<RegisterContractHandler>();
builder.Services.AddScoped<ReadContractHandler>();
builder.Services.AddScoped<VerifyContractHandler>();
builder.Services.AddScoped<VacancyPipelineQueries>();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    // Enums travel as the words the schema and the contract use, not as their ordinal:
    // a client that reads "status": 0 has to guess what zero means.
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    options.SerializerOptions.Converters.Add(new MoneyJsonConverter());
});

// The bearer is validated with the key that signed it. `MapInboundClaims` stays off so the
// claims keep the names the issuer wrote (sub, tenant_id, sid) instead of the long SOAP URIs.
// S-04: a known development key or the default database password refuses to boot in Production.
var signingKey = builder.Configuration["Auth:SigningKey"];
StartupGuards.EnsureUsable(
    signingKey,
    builder.Configuration.GetConnectionString("Default"),
    builder.Environment.IsDevelopment());

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Auth:Issuer"] ?? "cantera",
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Auth:Audience"] ?? "cantera-api",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey!)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "email",
        };
    });

// One binary, one service registration (NFR-8.4): Kestrel terminates TLS with the
// certificate the operator places on the host. A reverse proxy is optional, not a
// second moving part we install. Development without the certificate falls back to
// plain HTTP on 5080 so the skeleton stays runnable; production refuses to start.
var tls = builder.Configuration.GetSection("Tls");
var configuredCertificate = tls["CertificatePath"];
var certificatePath = string.IsNullOrWhiteSpace(configuredCertificate)
    ? null
    : Path.Combine(builder.Environment.ContentRootPath, configuredCertificate);

builder.WebHost.ConfigureKestrel(kestrel =>
{
    // S-11. Bounds the request body before the multipart parser reads it.
    kestrel.Limits.MaxRequestBodySize = 20 * 1024 * 1024;

    if (certificatePath is not null && File.Exists(certificatePath))
    {
        kestrel.ListenAnyIP(tls.GetValue("Port", 443), listen =>
        {
            listen.UseHttps(certificatePath, tls["CertificatePassword"], options =>
            {
                // NFR-4.1: the binary refuses TLS 1.0 and 1.1 even if the host's policy
                // would still allow them.
                options.SslProtocols = System.Security.Authentication.SslProtocols.Tls12
                    | System.Security.Authentication.SslProtocols.Tls13;
            });
        });
        return;
    }

    if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException(
            $"TLS certificate not found at '{certificatePath}'. Install the certificate or set Tls:CertificatePath.");
    }

    kestrel.ListenLocalhost(5080);
});

// S-15. Persist the DataProtection ring inside the storage root and wrap it with the host TLS
// certificate, so the framework warning about ephemeral/unencrypted keys does not apply. When no
// certificate is installed (plain-HTTP development) the default provider stays in place.
var dataProtectionStorage = builder.Configuration["Storage:Root"];
var storageBase = string.IsNullOrWhiteSpace(dataProtectionStorage)
    ? Path.Combine(AppContext.BaseDirectory, "storage")
    : Path.GetFullPath(dataProtectionStorage);
var dataProtectionKeys = Path.Combine(storageBase, ".dataprotection");

if (certificatePath is not null && File.Exists(certificatePath))
{
    Directory.CreateDirectory(dataProtectionKeys);
    var dataProtection = builder.Services
        .AddDataProtection()
        .SetApplicationName("cantera")
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeys));

    try
    {
        var protectionCertificate = X509CertificateLoader.LoadPkcs12FromFile(
            certificatePath, tls["CertificatePassword"] ?? string.Empty);

        if (protectionCertificate.HasPrivateKey && protectionCertificate.GetRSAPrivateKey() is not null)
        {
            dataProtection.ProtectKeysWithCertificate(protectionCertificate);
        }
    }
    catch (Exception exception) when (exception is CryptographicException or IOException or InvalidOperationException)
    {
        // Keep the persistent ring when the certificate is PEM or not RSA; it is still protected
        // by the storage permissions and the application never stores its own secrets there.
    }
}

var app = builder.Build();

// The effective scheme and host are set before anything reads them: the refresh cookie's
// same-origin check, the Secure flag and tenant resolution all depend on the public values.
app.UseForwardedHeaders();

await EnsureSchemaIsNotAheadAsync(app);

if (app.Configuration.GetValue("Database:MigrateOnStart", false))
{
    // S-03. The runtime connection is the application role, which is not the owner and does not
    // bypass the tenant policy. Applying DDL and reading the migration history as that role would
    // either fail or run around RLS, so the migration step needs the owner connection. The
    // installers apply migrations with the worker before starting this service and keep the owner
    // credential out of this file; a Production start with MigrateOnStart and no Owner is refused.
    var owner = app.Configuration.GetConnectionString("Owner");

    if (string.IsNullOrWhiteSpace(owner))
    {
        if (!app.Environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Database:MigrateOnStart needs ConnectionStrings:Owner outside Development. " +
                "Apply migrations with the worker --migrate and keep MigrateOnStart off.");
        }

        owner = app.Configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:Owner and ConnectionStrings:Default are both unset; nothing can migrate.");
    }

    var options = new DbContextOptionsBuilder<CanteraDbContext>()
        .UseNpgsql(owner)
        .Options;

    await using var migration = new CanteraDbContext(options);
    await migration.Database.MigrateAsync();
}
else
{
    // Warm the pool once: a cold first connection to the database can take longer than the
    // readiness ceiling and would make the first probe after a restart a false negative.
    // A failure here is logged and does not stop startup, because readiness is what reports it.
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider
        .GetRequiredService<SystemProbe>()
        .CanReachDatabaseAsync(TimeSpan.FromSeconds(10), app.Lifetime.ApplicationStopping);
}

app.Use(async (context, next) =>
{
    SecurityHeaders.Apply(context, app.Environment.IsDevelopment());
    await next();
});

// V2-026. The headers are set before the exception handler so a refusal carries them too: an
// error without nosniff is the same policy gap as a page without it.
app.UseExceptionHandler();

// NFR-6.3 and NFR-5.5: every request logs method, path and duration with the correlation id
// in a scope. The query string is deliberately absent: the directory callback carries a code
// and a state, and a token in a log is a token leaked.
app.Use(async (context, next) =>
{
    var logger = context.RequestServices
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("Cantera.Request");
    var started = Stopwatch.GetTimestamp();

    using (logger.BeginScope(new Dictionary<string, object?>
    {
        ["correlationId"] = context.TraceIdentifier,
        ["tenant"] = context.Request.Host.Host,
    }))
    {
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("HTTP {Method} {Path} started", context.Request.Method, context.Request.Path);
        }

        try
        {
            await next();
        }
        finally
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "HTTP {Method} {Path} finished {Status} in {ElapsedMs} ms",
                    context.Request.Method,
                    context.Request.Path,
                    context.Response.StatusCode,
                    (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
        }
    }
});

app.UseAuthentication();

// S-11. The per-user policies partition by the `sub` claim, so the limiter runs after the bearer
// has been validated instead of before it.
app.UseRateLimiter();

app.UseResponseCompression();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        var path = context.Context.Request.Path.Value ?? string.Empty;

        // Vite fingerprints everything under /assets, so a changed file gets a changed name.
        if (path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase))
        {
            context.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        }
        else if (path.EndsWith("index.html", StringComparison.OrdinalIgnoreCase))
        {
            context.Context.Response.Headers.CacheControl = "no-cache";
        }
    },
});

// One group, one guard: every endpoint in it passes through RoleGuardFilter, and the
// inventory test fails the build when one of them forgot to declare its rule.
var api = app.MapGroup("/api/v1").AddEndpointFilter<RoleGuardFilter>();
api.MapSystemEndpoints();
api.MapAuthEndpoints();
api.MapMfaEndpoints();
api.MapOidcEndpoints();
api.MapRoleEndpoints();
api.MapOrganizationsEndpoints();
api.MapOrganizationEndpoints();
api.MapEmployeeEndpoints();
api.MapUserEndpoints();
api.MapAdminApprovalEndpoints();
api.MapTemplateEndpoints();
api.MapInterviewStageEndpoints();
api.MapPublicationEndpoints();
api.MapDocumentEndpoints();
api.MapSettingsEndpoints();
api.MapLicenseEndpoints();
api.MapNotificationEndpoints();
api.MapSearchEndpoints();
api.MapReportEndpoints();
api.MapExportEndpoints();
api.MapAuditEndpoints();
api.MapChartEndpoints();
api.MapRequestEndpoints();
api.MapRequestApproverEndpoints();
api.MapVacancyEndpoints();
api.MapIntakeEndpoints();
api.MapCandidateEndpoints();
api.MapQuestionnaireEndpoints();
api.MapApplicationEndpoints();
api.MapContractTemplateEndpoints();
api.MapSigningAppointmentEndpoints();
api.MapTerminationScheduleEndpoints();
api.MapBusinessCalendarEndpoints();
api.MapClientSubmissionEndpoints();
api.MapPlacementEndpoints();
api.MapVacancyPipelineEndpoints();
api.MapHealthEndpoints();

// V2-013. The portal has its own group and its own guard: a portal token authenticates here and
// nowhere else, and an internal token is not a portal session.
var portal = app.MapGroup("/api/v1/portal").AddEndpointFilter<PortalGuardFilter>();
portal.MapPortalEndpoints();

var webRoot = app.Environment.WebRootPath;
if (webRoot is not null && File.Exists(Path.Combine(webRoot, "index.html")))
{
    app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = context =>
        context.Context.Response.Headers.CacheControl = "no-cache",
});
}

await app.RunAsync();

/// <summary>
/// SYS-04. Refuses to start when the database carries a migration this binary does not know, before
/// applying anything. A database that cannot be reached is not an ahead schema: readiness reports
/// the outage, and failing here would turn a restart into a dead service nobody can diagnose.
/// </summary>
static async Task EnsureSchemaIsNotAheadAsync(WebApplication application)
{
    await using var scope = application.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<CanteraDbContext>();

    var known = db.Database.GetMigrations().ToList();

    List<string> applied;

    try
    {
        applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
    }
    catch (Exception failure)
    {
        application.Logger.LogWarning(
            failure,
            "The schema check could not read the migration history; startup continues and readiness reports the database.");
        return;
    }

    var ahead = SchemaGuard.Ahead(applied, known);

    if (ahead.Count == 0)
    {
        return;
    }

    var message =
        $"SCHEMA_AHEAD: the database has migrations this binary does not know: {string.Join(", ", ahead)}. "
        + "Restore the previous binary or install the newer one; this build cannot model the schema.";

#pragma warning disable CA1873 // The message is built once, for the log and the exception.
    application.Logger.LogCritical("{Message}", message);
#pragma warning restore CA1873

    throw new InvalidOperationException(message);
}

/// <summary>Visible to the integration tests so they can host this application in memory.</summary>
public partial class Program;








