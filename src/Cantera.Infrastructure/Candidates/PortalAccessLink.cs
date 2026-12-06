using Cantera.Application.Candidates;
using Microsoft.Extensions.Configuration;

namespace Cantera.Infrastructure.Candidates;

/// <summary>V2-021. The public portal URL from configuration, with the access id as the query value.</summary>
public sealed class PortalAccessLink(IConfiguration configuration) : IPortalAccessLink
{
    public string ForAccess(Guid accessId)
    {
        var root = configuration["App:PublicUrl"];
        var baseUrl = string.IsNullOrWhiteSpace(root) ? "https://localhost" : root.TrimEnd('/');

        return $"{baseUrl}/portal?acceso={accessId:D}";
    }
}
