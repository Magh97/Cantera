using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Cantera.Application.Storage;
using Cantera.Domain.Common;

namespace Cantera.Infrastructure.Storage;

/// <summary>
/// G1. ClamAV over the clamd TCP INSTREAM protocol: zINSTREAM, length-prefixed chunks and a zero
/// terminator. A FOUND verdict refuses the file with FILE_REJECTED; an unreachable scanner, a
/// timeout or any other answer also refuses it, because a scan that did not run is not a pass.
/// </summary>
public sealed class ClamAvUploadScanner : IUploadScanner
{
    private const int ChunkSize = 81_920;
    private const int MaxResponseBytes = 4_096;

    private readonly string _host;
    private readonly int _port;
    private readonly TimeSpan _timeout;

    public ClamAvUploadScanner(string? host, int port, TimeSpan? timeout = null)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Antivirus:Host is required when Antivirus:Enabled is true.");
        }

        if (port is < 1 or > 65_535)
        {
            throw new InvalidOperationException("Antivirus:Port must be between 1 and 65535.");
        }

        _host = host.Trim();
        _port = port;
        _timeout = timeout ?? TimeSpan.FromSeconds(10);
    }

    public async Task ScanAsync(
        ReadOnlyMemory<byte> content, string originalName, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(_host, _port, timeout.Token);
            await using var stream = client.GetStream();

            await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), timeout.Token);

            for (var offset = 0; offset < content.Length; offset += ChunkSize)
            {
                var length = Math.Min(ChunkSize, content.Length - offset);
                var prefix = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(prefix, length);
                await stream.WriteAsync(prefix, timeout.Token);
                await stream.WriteAsync(content.Slice(offset, length), timeout.Token);
            }

            await stream.WriteAsync(new byte[4], timeout.Token);
            await stream.FlushAsync(timeout.Token);

            var buffer = new byte[1024];
            using var response = new MemoryStream();

            while (response.Length < MaxResponseBytes)
            {
                var read = await stream.ReadAsync(buffer, timeout.Token);

                if (read == 0)
                {
                    break;
                }

                response.Write(buffer, 0, read);

                if (response.GetBuffer().AsSpan(0, (int)response.Length).Contains((byte)0))
                {
                    break;
                }
            }

            var answer = Encoding.ASCII
                .GetString(response.ToArray())
                .Trim('\0', '\r', '\n', ' ');

            if (string.Equals(answer, "stream: OK", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (answer.Contains("FOUND", StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException(
                    ErrorCodes.FileRejected,
                    "The file did not pass the antivirus scan.",
                    field: "file");
            }

            throw Unavailable();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unavailable();
        }
        catch (SocketException)
        {
            throw Unavailable();
        }
        catch (IOException)
        {
            throw Unavailable();
        }
    }

    private static DomainException Unavailable() =>
        new(ErrorCodes.FileRejected, "The antivirus scan could not be completed.", field: "file");
}
