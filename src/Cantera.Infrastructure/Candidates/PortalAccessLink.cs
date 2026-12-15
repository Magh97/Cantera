using Cantera.Application.Candidates;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Candidates;

/// <summary>
/// V2-021 and S-14. The public portal URL from configuration, with the access id in the fragment:
/// the browser never sends it to the server or reverse-proxy request logs, and the portal strips it
/// from the address bar once it is read (old <c>?acceso=</c> links still open the sheet).
/// </summary>
public sealed class PortalAccessLink(IConfiguration configuration) : IPortalAccessLink
{
    public string ForAccess(Guid accessId)
    {
        var root = configuration["App:PublicUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(root) ? "https://localhost" : root.TrimEnd('/');

        return $"{baseUrl}/portal#acceso={accessId:D}";
    }
}
