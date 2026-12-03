namespace Cantera.Domain.Candidates;

/// <summary>
/// CVS-03 and CVS-05. The bytes of every file that ever arrived, named by their own content: the
/// hash is the identity, so the same CV sent twice is one row here and two receipts elsewhere. The
/// storage key is where the adapter put it; nothing outside the adapter reads that string.
/// </summary>
public sealed class StoredFile
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid TenantId { get; set; }

    public string StorageKey { get; set; } = string.Empty;

    public string Sha256 { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string Mime { get; set; } = string.Empty;

    public string OriginalName { get; set; } = string.Empty;

    /// <summary>Null when the file arrived by mailbox: nobody uploaded it, a message did.</summary>
    public Guid? UploadedBy { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
