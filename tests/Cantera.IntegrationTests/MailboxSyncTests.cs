using System.Text;
using Cantera.Application.Intakes;
using Cantera.Application.Mailboxes;
using Cantera.Application.Storage;
using Cantera.Domain.Candidates;
using Cantera.Infrastructure.Intakes;
using Cantera.Infrastructure.Persistence;
using Cantera.Infrastructure.Notifications;
using Cantera.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Cantera.IntegrationTests;

/// <summary>
/// T-054, CVS-01 and CVS-08. A stub mailbox that returns the same messages twice proves the two
/// halves of the criterion: the second poll writes nothing new, and a message without an attachment
/// writes no row. The receipts keep sender, subject and received instant, and two distinct messages
/// carrying the same CV share one stored file and end one of them as duplicate.
/// </summary>
public sealed class MailboxSyncTests : IClassFixture<PostgresFixture>, IDisposable
{
    private readonly PostgresFixture _fixture;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"cantera-mail-{Guid.NewGuid():N}");

    public MailboxSyncTests(PostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Two_polls_over_the_same_mailbox_do_not_duplicate_receipts()
    {
        var messageId = $"m-{Guid.NewGuid():N}";
        var mailbox = new StubMailbox([
            Message(messageId, Cv()),
            Message($"m-{Guid.NewGuid():N}", attachments: []),
        ]);

        var first = await RunAsync(mailbox);
        var second = await RunAsync(mailbox);

        Assert.Equal(1, first.Processed);
        Assert.Equal(1, first.Skipped);
        Assert.Equal(0, second.Processed);
        Assert.Equal(2, second.Skipped);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var receipts = await db.Intakes.AsNoTracking()
            .Where(intake => intake.MessageId == messageId)
            .ToListAsync();

        Assert.Single(receipts);
        Assert.Equal(IntakeStatus.Unrouted, receipts[0].Status);
        Assert.Equal("postulante@example.test", receipts[0].FromAddress);
        Assert.Equal("Mi CV", receipts[0].Subject);

        await transaction.CommitAsync();
    }

    [Fact]
    public async Task Two_messages_with_the_same_file_share_one_stored_file()
    {
        var content = Cv();
        var firstId = $"m-{Guid.NewGuid():N}";
        var secondId = $"m-{Guid.NewGuid():N}";

        var mailbox = new StubMailbox([
            Message(firstId, content),
            Message(secondId, content),
        ]);

        var result = await RunAsync(mailbox);
        Assert.Equal(2, result.Processed);

        await using var db = _fixture.CreateContext();
        await using var transaction = await db.BeginTenantTransactionAsync(_fixture.Login.Id);

        var receipts = await db.Intakes.AsNoTracking()
            .Where(intake => intake.MessageId == firstId || intake.MessageId == secondId)
            .OrderBy(intake => intake.MessageId)
            .ToListAsync();

        Assert.Equal(2, receipts.Count);
        Assert.Equal(receipts[0].FileId, receipts[1].FileId);
        Assert.Contains(receipts, receipt => receipt.Status == IntakeStatus.Duplicate);
        Assert.Single(await db.StoredFiles.AsNoTracking()
            .Where(file => file.Id == receipts[0].FileId)
            .ToListAsync());

        await transaction.CommitAsync();
    }

    private async Task<MailboxSyncResult> RunAsync(StubMailbox mailbox)
    {
        await using var db = _fixture.CreateContext();
        var tenant = new CurrentTenant();
        tenant.Bind(_fixture.Login.Id);

        var handler = new SyncMailboxHandler(
            mailbox,
            new StubAccount(),
            new EfIntakeDirectory(db, tenant, new EfNotifier(db, tenant)),
            new LocalFileStorage(_root));

        return await handler.HandleAsync(CancellationToken.None);
    }

    private static IncomingMessage Message(string messageId, byte[]? content)
    {
        IReadOnlyList<MailAttachment> attachments = content is null
            ? []
            : [new MailAttachment("cv.pdf", "application/pdf", content)];

        return new IncomingMessage(
            messageId,
            "postulante@example.test",
            "Mi CV",
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero),
            attachments);
    }

    private static IncomingMessage Message(string messageId, IReadOnlyList<MailAttachment> attachments) =>
        new(
            messageId,
            "postulante@example.test",
            "Mi CV",
            new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero),
            attachments);

    private static byte[] Cv()
    {
        var bytes = new byte[64 * 1024];
        Encoding.ASCII.GetBytes($"%PDF-1.7 {Guid.NewGuid():N}\n").CopyTo(bytes, 0);
        return bytes;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class StubMailbox(IReadOnlyList<IncomingMessage> messages) : IMailbox
    {
        public Task<IReadOnlyList<IncomingMessage>> FetchAsync(
            MailboxAccount account, CancellationToken cancellationToken) =>
            Task.FromResult(messages);
    }

    private sealed class StubAccount : IMailboxAccountProvider
    {
        public Task<MailboxAccount> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new MailboxAccount("mail.example.test", 993, "cv", "secreto", true));
    }
}
