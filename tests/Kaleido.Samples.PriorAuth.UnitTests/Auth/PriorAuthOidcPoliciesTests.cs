using System.Security.Claims;
using Kaleido.Samples.PriorAuth.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kaleido.Samples.PriorAuth.UnitTests.Auth;

public sealed class PriorAuthOidcPoliciesTests
{
    private readonly IAuthorizationService _authorization =
        new ServiceCollection()
            .AddLogging()
            .AddPriorAuthOidc(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PriorAuth:Identity:Issuer"] = "https://identity.example/realms/priorauth",
                ["PriorAuth:Identity:Audience"] = "radiology",
                ["PriorAuth:Identity:TrustedServiceClients:0"] = "priorauth-intake",
                ["PriorAuth:Identity:TrustedServiceClients:1"] = "priorauth-radiology"
            }).Build())
            .BuildServiceProvider()
            .GetRequiredService<IAuthorizationService>();

    public static TheoryData<string, string, bool> Cases => new()
    {
        { "direct", DevAuthPolicies.AuthenticatedUser, true },
        { "direct", DevAuthPolicies.InternalCaller, false },
        { "direct", DevAuthPolicies.OnBehalfOfUser, false },
        { "direct", DevAuthPolicies.LocalRegistryReader, false },
        { "exchanged", DevAuthPolicies.InternalCaller, true },
        { "exchanged", DevAuthPolicies.OnBehalfOfUser, true },
        { "exchanged", DevAuthPolicies.LocalRegistryReader, false },
        { "service", DevAuthPolicies.InternalCaller, true },
        { "service", DevAuthPolicies.OnBehalfOfUser, false },
        { "service", DevAuthPolicies.LocalRegistryReader, true },
        { "untrusted", DevAuthPolicies.InternalCaller, false },
        { "untrusted", DevAuthPolicies.OnBehalfOfUser, false },
        { "untrusted", DevAuthPolicies.LocalRegistryReader, false },
        { "anonymous", DevAuthPolicies.AuthenticatedUser, false }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task OnlyTrustedServiceClientsMayActForUsers(string kind, string policy, bool expected)
    {
        var claims = kind switch
        {
            "direct" => new[] { new Claim("sub", "user-bob"), new Claim("azp", "priorauth-ui"), new Claim("preferred_username", "bob") },
            "exchanged" => new[] { new Claim("sub", "user-bob"), new Claim("azp", "priorauth-intake"), new Claim("preferred_username", "bob") },
            "service" => new[] { new Claim("sub", "service-intake"), new Claim("azp", "priorauth-intake"), new Claim(ClaimTypes.Role, "priorauth-service") },
            "untrusted" => new[] { new Claim("sub", "user-bob"), new Claim("azp", "attacker"), new Claim("preferred_username", "bob") },
            _ => []
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, kind == "anonymous" ? null : "test"));

        var result = await _authorization.AuthorizeAsync(principal, policy);

        Assert.Equal(expected, result.Succeeded);
    }
}
