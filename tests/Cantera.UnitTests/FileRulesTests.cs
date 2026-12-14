using System.IO.Compression;
using System.Text;
using Cantera.Application.Storage;
using Cantera.Domain.Common;

namespace Cantera.UnitTests;

/// <summary>
/// T-052 and CVS-06. The file rules stated without a disk: what a CV may be, and the four ways a
/// file that is not one is refused. Every no is <c>FILE_REJECTED</c> with the reason in the message.
/// </summary>
public sealed class FileRulesTests
{
    [Fact]
    public void A_pdf_is_accepted()
    {
        FileRules.Validate("cv.pdf", Encoding.ASCII.GetBytes("%PDF-1.7 contenido"));
    }

    [Fact]
    public void An_extension_is_read_without_case()
    {
        FileRules.Validate("CV.PDF", Encoding.ASCII.GetBytes("%PDF-1.7 contenido"));
    }

    [Fact]
    public void An_executable_is_refused_even_when_it_is_named_pdf()
    {
        var refusal = Assert.Throws<DomainException>(() =>
            FileRules.Validate("cv.pdf", [(byte)'M', (byte)'Z', 0x00, 0x00]));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);
        Assert.Contains("executable", refusal.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_forbidden_extension_is_refused()
    {
        var refusal = Assert.Throws<DomainException>(() =>
            FileRules.Validate("cv.exe", [(byte)'M', (byte)'Z']));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);
    }

    [Fact]
    public void A_file_over_fifteen_megabytes_is_refused()
    {
        var tooLarge = new byte[FileRules.MaxBytes + 1];

        var refusal = Assert.Throws<DomainException>(() => FileRules.Validate("cv.pdf", tooLarge));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);
        Assert.Contains("15 MB", refusal.Message);
    }

    [Fact]
    public void An_encrypted_archive_is_refused()
    {
        // A ZIP local header with the encryption bit set: DOCX and ODT are ZIPs, so a document
        // written with a password carries the same bit.
        byte[] encrypted = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x01, 0x00, 0x00, 0x00];

        var refusal = Assert.Throws<DomainException>(() => FileRules.Validate("cv.docx", encrypted));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);
        Assert.Contains("password", refusal.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void An_encrypted_pdf_is_refused()
    {
        var content = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<< /Encrypt 2 0 R >>\nendobj\n");

        var refusal = Assert.Throws<DomainException>(() => FileRules.Validate("cv.pdf", content));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);
        Assert.Contains("password", refusal.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void An_unsupported_type_is_refused()
    {
        var refusal = Assert.Throws<DomainException>(() =>
            FileRules.Validate("notas.txt", Encoding.ASCII.GetBytes("hola")));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);
    }

    [Fact]
    public void The_rules_return_the_mime_detected_from_the_bytes()
    {
        Assert.Equal(
            "application/pdf",
            FileRules.Validate("cv.pdf", Encoding.ASCII.GetBytes("%PDF-1.7 contenido")));

        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            FileRules.Validate("cv.docx", Zip("word/document.xml")));

        Assert.Equal(
            "application/vnd.oasis.opendocument.text",
            FileRules.Validate("cv.odt", Zip("mimetype", "content.xml")));
    }

    [Fact]
    public void A_word_file_with_open_document_bytes_is_refused()
    {
        var refusal = Assert.Throws<DomainException>(() =>
            FileRules.Validate("cv.docx", Zip("mimetype", "content.xml")));

        Assert.Equal(ErrorCodes.FileRejected, refusal.Code);
    }

    private static byte[] Zip(params string[] entries)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in entries)
            {
                var item = archive.CreateEntry(entry);

                using var writer = new StreamWriter(item.Open());
                writer.Write(entry == "mimetype" ? "application/vnd.oasis.opendocument.text" : "<xml />");
            }
        }

        return stream.ToArray();
    }
}
