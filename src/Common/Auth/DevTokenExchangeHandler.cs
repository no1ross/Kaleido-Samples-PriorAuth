using System.Security.Claims;
using Kaleido.Transport.Client.Calls;
using Microsoft.Extensions.Configuration;

namespace Kaleido.Samples.PriorAuth.Auth;

/// <summary>
/// The sample's token exchange on the Kaleido clients (a dev stand-in for a real identity provider's
/// exchange; Kaleido no1ross/Kaleido#574). Added with <c>AddKaleidoClientHandler&lt;DevTokenExchangeHandler&gt;()</c>
/// on a host with <c>Kaleido:OnBehalfOfCalls = Exchange</c>:
/// <list type="bullet">
/// <item><description>A call made for a caller gets a new dev token for that user, with the user's own roles
/// unchanged. On a service, this service is the token's <see cref="DevAuthClaims.Actor"/>, so downstream
/// audit records the real user and the hop, and internal-only capabilities (<see cref="DevAuthPolicies.InternalCaller"/>)
/// see the hop. On the router (<c>DevAuth:ExchangeActsAs = User</c>) the token names no actor: an MCP edge
/// exchanges the agent's token for the platform, and an actor there would satisfy <c>InternalCaller</c>.</description></item>
/// <item><description>The service's own calls (registry, heartbeats) get the service's own token.</description></item>
/// </list>
/// Kaleido's guard runs after it: an anonymous caller's call carries nothing, whatever is set here.
/// </summary>
public sealed class DevTokenExchangeHandler(IConfiguration configuration)
    : DelegatingHandler
{
    /// <summary>Whether a caller's exchanged token names this service as its actor (<c>Service</c>, the default) or none (<c>User</c>).</summary>
    public const string ExchangeActsAsConfigName = "DevAuth:ExchangeActsAs";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var key = configuration[DevTokenIssuer.AuthKeyConfigName] ?? DevTokenIssuer.DefaultKey;
        var serviceName = configuration["Kaleido:ServiceName"] ?? "unknown";
        var call = KaleidoCallContext.Of(request);

        var token = call switch
        {
            { Purpose: KaleidoCallPurpose.OnBehalfOfCaller, Caller: { } user } => DevTokenIssuer.Issue(
                user.Identity?.Name ?? "unknown",
                [.. user.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value)],
                key,
                actor: ActsAsUser ? null : serviceName),
            { Purpose: KaleidoCallPurpose.ServiceOwn } => DevTokenIssuer.IssueServiceToken(serviceName, key),
            _ => null,
        };

        if (token is not null)
        {
            request.Headers.Remove("Authorization");
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
        }

        return base.SendAsync(request, cancellationToken);
    }

    private bool ActsAsUser =>
        string.Equals(configuration[ExchangeActsAsConfigName], "User", StringComparison.OrdinalIgnoreCase);
}
