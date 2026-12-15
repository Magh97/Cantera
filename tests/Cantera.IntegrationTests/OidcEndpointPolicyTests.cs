using System.Net;
using System.Text;
using Cantera.Application.Iam.Oidc;
using Cantera.Application.Tenancy;
using Cantera.Domain.Common;
using Cantera.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;

namespace Cantera.IntegrationTests;

/// <summary>
/// S-09. The tenant administrator configures the directory, so discovery, token and JWKS URLs are
/// untrusted input: https only (except an explicit loopback development switch), no private,
/// loopback, link-local or metadata addresses, no redirects and the discovery issuer must match.
/// </summary>
public sealed class OidcEndpointPolicyTests
{
    private const string PublicAddress = "93.184.216.34";
    private static readonly string[] PublicAddresses = [PublicAddress];
    private static readonly string[] PrivateAddresses = ["10.20.30.40"];
    private static readonly string[] LoopbackAddresses = ["127.0.0.1"];

    [Theory]
    [InlineData("https://127.0.0.1/issuer")]
    [InlineData("https://10.0.0.5/issuer")]
    [InlineData("https://172.16.0.9/issuer")]
    [InlineData("https://192.168.1.10/issuer")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://100.64.0.1/issuer")]
    [InlineData("https://[::1]/issuer")]
    [InlineData("https://[fe80::1]/issuer")]
    [InlineData("https://[fc00::1]/issuer")]
    [InlineData("https://metadata.google.internal/computeMetadata/v1")]
    [InlineData("http://idp.example/issuer")]
    [InlineData("file:///etc/passwd")]
    public async Task Private_reserved_metadata_and_plain_http_urls_are_refused(string url)
    {
        var policy = Policy(("idp.example", new[] { PublicAddress }));

        var failure = await Assert.ThrowsAsync<DomainException>(
            () => policy.ValidateAsync(url, CancellationToken.None));

        Assert.Equal(ErrorCodes.OidcProviderError, failure.Code);
    }

    [Fact]
    public async Task A_public_issuer_is_accepted_and_an_allowlisted_private_host_is_accepted()
    {
        var publicPolicy = Policy(("idp.example", PublicAddresses));
        var accepted = await publicPolicy.ValidateAsync("https://idp.example/realms/cantera", CancellationToken.None);
        Assert.Equal("idp.example", accepted.Host);

        var internalPolicy = Policy(
            ("idp.internal", PrivateAddresses),
            ("Auth:Oidc:AllowedPrivateHosts", "idp.internal"));
        var internalAccepted = await internalPolicy.ValidateAsync(
            "https://idp.internal/realms/cantera", CancellationToken.None);
        Assert.Equal("idp.internal", internalAccepted.Host);
    }

    [Fact]
    public async Task Loopback_http_requires_the_explicit_development_switch()
    {
        var closed = Policy(("localhost", LoopbackAddresses));
        await Assert.ThrowsAsync<DomainException>(
            () => closed.ValidateAsync("http://localhost:8082/realms/cantera", CancellationToken.None));

        var development = Policy(
            ("localhost", LoopbackAddresses),
            ("Auth:Oidc:AllowInsecureLoopback", "true"));
        var accepted = await development.ValidateAsync(
            "http://localhost:8082/realms/cantera", CancellationToken.None);
        Assert.Equal("localhost", accepted.Host);
    }

    [Fact]
    public async Task A_host_that_resolves_to_a_private_address_is_refused()
    {
        var policy = Policy(("idp.internal", PrivateAddresses));

        var failure = await Assert.ThrowsAsync<DomainException>(
            () => policy.ValidateAsync("https://idp.internal/realms/cantera", CancellationToken.None));

        Assert.Equal(ErrorCodes.OidcProviderError, failure.Code);
    }

    [Fact]
    public async Task A_host_that_does_not_resolve_is_refused()
    {
        var policy = new OidcEndpointPolicy(
            Configuration(),
            (_, _) => throw new HttpRequestException("DNS failure"));

        var failure = await Assert.ThrowsAsync<DomainException>(
            () => policy.ValidateAsync("https://idp.example/issuer", CancellationToken.None));

        Assert.Equal(ErrorCodes.OidcProviderError, failure.Code);
    }

    [Fact]
    public async Task The_discovery_issuer_must_match_the_configured_issuer()
    {
        var policy = Policy(("idp.example", new[] { PublicAddress }));
        var json = """
            {
              "issuer": "https://other.example",
              "authorization_endpoint": "https://idp.example/authorize",
              "token_endpoint": "https://idp.example/token",
              "jwks_uri": "https://idp.example/jwks"
            }
            """;
        var provider = new OidcProvider(policy, new HttpClient(new StubHandler(json)));

        var failure = await Assert.ThrowsAsync<DomainException>(() => provider.BuildAuthorizeUrlAsync(
            new OidcConfiguration("https://idp.example", "client", null),
            "https://app.example/callback",
            "state",
            "nonce",
            "challenge",
            CancellationToken.None));

        Assert.Equal(ErrorCodes.OidcProviderError, failure.Code);
        Assert.Contains("issuer", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_discovery_endpoint_pointing_to_a_private_address_is_refused()
    {
        var policy = Policy(("idp.example", new[] { PublicAddress }));
        var json = """
            {
              "issuer": "https://idp.example",
              "authorization_endpoint": "https://idp.example/authorize",
              "token_endpoint": "https://10.0.0.8/token",
              "jwks_uri": "https://idp.example/jwks"
            }
            """;
        var provider = new OidcProvider(policy, new HttpClient(new StubHandler(json)));

        var failure = await Assert.ThrowsAsync<DomainException>(() => provider.BuildAuthorizeUrlAsync(
            new OidcConfiguration("https://idp.example", "client", null),
            "https://app.example/callback",
            "state",
            "nonce",
            "challenge",
            CancellationToken.None));

        Assert.Equal(ErrorCodes.OidcProviderError, failure.Code);
    }

    [Fact]
    public async Task A_valid_discovery_builds_the_authorization_url()
    {
        var policy = Policy(("idp.example", new[] { PublicAddress }));
        var json = """
            {
              "issuer": "https://idp.example/realms/cantera",
              "authorization_endpoint": "https://idp.example/realms/cantera/authorize",
              "token_endpoint": "https://idp.example/realms/cantera/token",
              "jwks_uri": "https://idp.example/realms/cantera/jwks"
            }
            """;
        var provider = new OidcProvider(policy, new HttpClient(new StubHandler(json)));

        var url = await provider.BuildAuthorizeUrlAsync(
            new OidcConfiguration("https://idp.example/realms/cantera/", "client", null),
            "https://app.example/callback",
            "state",
            "nonce",
            "challenge",
            CancellationToken.None);

        Assert.StartsWith("https://idp.example/realms/cantera/authorize?", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", url, StringComparison.Ordinal);
    }

    private static OidcEndpointPolicy Policy(
        (string Host, string[] Addresses) host,
        params (string Key, string Value)[] extra)
    {
        return new OidcEndpointPolicy(Configuration(extra), (name, _) =>
            Task.FromResult(name == host.Host
                ? host.Addresses.Select(IPAddress.Parse).ToArray()
                : Array.Empty<IPAddress>()));
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] extra)
    {
        var values = new Dictionary<string, string?>();

        foreach (var (key, value) in extra)
        {
            values[key] = value;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private sealed class StubHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
    }
}
