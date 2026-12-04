using Cantera.Application.Abstractions;
using Cantera.Application.Notifications;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-104, NOT-01 and SCR-12. A template is key plus locale; a duplicate is CONFLICT; an edit is a
/// patch; the renderer leaves an unknown variable visible; and a rejection falls back to the default
/// when the stage has no template of its own.
/// </summary>
public sealed class NotificationTemplateTests : IClassFixture<PostgresFixture>
{
    private readonly PostgresFixture _fixture;

    public NotificationTemplateTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task A_created_template_appears_in_the_list()
    {
        var key = $"test.{Guid.NewGuid():N}"[..20];
        await using var db = _fixture.CreateContext();
        var handler = Handler(db);

        var created = await handler.CreateAsync(
            key, null, "Asunto {puesto}", "Cuerpo {candidato}", CancellationToken.None);

        Assert.Equal(key, created.Key);
        Assert.Equal(NotificationKeys.DefaultLocale, created.Locale);

        var rows = await handler.ListAsync(CancellationToken.None);
        Assert.Contains(rows, row => row.Id == created.Id && row.Subject == "Asunto {puesto}");
    }

    [Fact]
    public async Task A_duplicate_key_and_locale_is_conflict()
    {
        var key = $"test.{Guid.NewGuid():N}"[..20];
        await using var db = _fixture.CreateContext();
        var handler = Handler(db);

        await handler.CreateAsync(key, null, "Asunto", "Cuerpo", CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<DomainException>(() =>
            handler.CreateAsync(key, null, "Otro asunto", "Otro cuerpo", CancellationToken.None));

        Assert.Equal(ErrorCodes.Conflict, refusal.Code);
    }

    [Fact]
    public async Task Editing_changes_only_the_fields_it_receives()
    {
        var key = $"test.{Guid.NewGuid():N}"[..20];
        await using var db = _fixture.CreateContext();
        var handler = Handler(db);

        var created = await handler.CreateAsync(key, null, "Asunto", "Cuerpo", CancellationToken.None);
        var updated = await handler.UpdateAsync(created.Id, "Nuevo asunto", null, null, CancellationToken.None);

        Assert.Equal("Nuevo asunto", updated.Subject);
        Assert.Equal("Cuerpo", updated.Body);
        Assert.True(updated.Active);
    }

    [Fact]
    public void The_renderer_replaces_known_values_and_leaves_unknown_tokens_visible()
    {
        var text = NotificationRenderer.Render(
            "Hola {candidato}, {puesto} el {fecha}",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["candidato"] = "Lucía",
                ["puesto"] = "Ejecutiva",
            });

        Assert.Equal("Hola Lucía, Ejecutiva el {fecha}", text);
    }

    [Fact]
    public async Task A_rejection_falls_back_to_the_default_when_the_stage_has_no_template()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var stage = $"stage{suffix}";
        await using var db = _fixture.CreateContext();
        var handler = Handler(db);

        var existing = await handler.ListAsync(CancellationToken.None);

        if (existing.All(row => row.Key != NotificationKeys.ApplicationRejected))
        {
            await handler.CreateAsync(
                NotificationKeys.ApplicationRejected, null, "Rechazo", "Plantilla general", CancellationToken.None);
        }

        var fallback = await handler.FindRejectionAsync(stage, CancellationToken.None);
        Assert.NotNull(fallback);
        Assert.Equal(NotificationKeys.ApplicationRejected, fallback.Key);

        await handler.CreateAsync(
            NotificationKeys.RejectionFor(stage), null, "Rechazo de etapa", "Plantilla de la etapa", CancellationToken.None);

        var specific = await handler.FindRejectionAsync(stage, CancellationToken.None);
        Assert.NotNull(specific);
        Assert.Equal(NotificationKeys.RejectionFor(stage), specific.Key);
    }

    private NotificationTemplateHandlers Handler(CanteraDbContext db)
    {
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Acme.Id);
        return new NotificationTemplateHandlers(new EfNotificationTemplateDirectory(db, tenant), tenant);
    }
}
