using Cantera.Api.Endpoints;
using Cantera.Api.Middleware;
using Cantera.Application.Iam.Login;
using Cantera.Application.Iam.Refresh;
using Cantera.Infrastructure;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddScoped<LoginHandler>();
builder.Services.AddScoped<RefreshSessionHandler>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);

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
    if (certificatePath is not null && File.Exists(certificatePath))
    {
        kestrel.ListenAnyIP(tls.GetValue("Port", 443), listen =>
            listen.UseHttps(certificatePath, tls["CertificatePassword"]));
        return;
    }

    if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException(
            $"TLS certificate not found at '{certificatePath}'. Install the certificate or set Tls:CertificatePath.");
    }

    kestrel.ListenLocalhost(5080);
});

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStart", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<CanteraDbContext>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGroup("/api/v1").MapSystemEndpoints();
app.MapGroup("/api/v1").MapAuthEndpoints();

var webRoot = app.Environment.WebRootPath;
if (webRoot is not null && File.Exists(Path.Combine(webRoot, "index.html")))
{
    app.MapFallbackToFile("index.html");
}

await app.RunAsync();

/// <summary>Visible to the integration tests so they can host this application in memory.</summary>
public partial class Program;
