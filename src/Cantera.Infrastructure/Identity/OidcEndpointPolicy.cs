using System.Net;
using Cantera.Domain.Common;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Identity;

/// <summary>
/// S-09. The directory is configured by a tenant administrator, so every URL the API fetches from
/// it is untrusted input. HTTPS is required; a host that resolves to loopback, private, link-local,
/// multicast, unspecified or cloud-metadata space is refused unless the operator listed it in
/// Auth:Oidc:AllowedPrivateHosts (on-premise IdP). Loopback HTTP is allowed only with the explicit
/// development switch Auth:Oidc:AllowInsecureLoopback.
/// </summary>
public sealed class OidcEndpointPolicy
{
    private readonly bool _allowInsecureLoopback;
    private readonly HashSet<string> _allowedPrivateHosts;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;

    public OidcEndpointPolicy(IConfiguration configuration)
        : this(configuration, static (host, cancellationToken) => Dns.GetHostAddressesAsync(host, cancellationToken))
    {
    }

    public OidcEndpointPolicy(
        IConfiguration configuration,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve)
    {
        _allowInsecureLoopback = bool.TryParse(
            configuration["Auth:Oidc:AllowInsecureLoopback"], out var allowLoopback) && allowLoopback;
        _resolve = resolve;
        _allowedPrivateHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var host in (configuration["Auth:Oidc:AllowedPrivateHosts"] ?? string.Empty)
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            _allowedPrivateHosts.Add(host.Trim('[', ']'));
        }
    }

    public async Task<Uri> ValidateAsync(string? url, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            throw Refused("The directory URL is not an absolute URL.");
        }

        var loopback = IsLoopbackName(uri.Host);

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            // HTTPS is always accepted at the scheme level.
        }
        else if (uri.Scheme == Uri.UriSchemeHttp && _allowInsecureLoopback && loopback)
        {
            // Development and e2e use a local Keycloak over plain HTTP on purpose.
        }
        else
        {
            throw Refused("The directory URL must use https.");
        }

        if (IsMetadataHost(uri.Host))
        {
            throw Refused("The directory URL points to a metadata service.");
        }

        if (_allowedPrivateHosts.Contains(uri.Host.Trim('[', ']'))
            || (_allowInsecureLoopback && loopback))
        {
            return uri;
        }

        var addresses = await ResolveAsync(uri, cancellationToken);

        if (addresses.Length == 0)
        {
            throw Refused("The directory host did not resolve to an address.");
        }

        if (addresses.Any(IsPrivateOrReserved))
        {
            throw Refused("The directory URL points to a private or reserved address.");
        }

        return uri;
    }

    private async Task<IPAddress[]> ResolveAsync(Uri uri, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var literal))
        {
            return [literal];
        }

        try
        {
            return await _resolve(uri.DnsSafeHost, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            throw Refused("The directory host could not be resolved.");
        }
    }

    private static bool IsLoopbackName(string host)
    {
        var normalized = host.Trim('[', ']').TrimEnd('.');

        if (normalized.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(normalized, out var address) && IPAddress.IsLoopback(address);
    }

    private static bool IsMetadataHost(string host)
    {
        var normalized = host.Trim('[', ']').TrimEnd('.');

        return normalized.Equals("metadata.google.internal", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("metadata.goog", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("instance-data", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("instance-data.ec2.internal", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("metadata.azure.internal", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPrivateOrReserved(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == global::System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();

            return bytes[0] == 0
                || bytes[0] == 10
                || bytes[0] == 127
                || (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
                || (bytes[0] == 169 && bytes[1] == 254)
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 0 && bytes[2] is 0 or 2)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 198 && bytes[1] is 18 or 19)
                || (bytes[0] == 198 && bytes[1] == 51 && bytes[2] == 100)
                || (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113)
                || bytes[0] >= 224;
        }

        var v6 = address.GetAddressBytes();

        return IPAddress.IPv6Any.Equals(address)
            || IPAddress.IPv6Loopback.Equals(address)
            || (v6[0] & 0xfe) == 0xfc
            || (v6[0] == 0xfe && (v6[1] & 0xc0) is 0x80 or 0xc0)
            || v6[0] == 0xff;
    }

    private static DomainException Refused(string reason) =>
        new(ErrorCodes.OidcProviderError, reason);
}
