using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Kaleido.Samples.PriorAuth.Auth;

public sealed class EventPublisherAuthHandler(IConfiguration configuration, IHttpClientFactory httpClientFactory)
    : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var endpoint = configuration["PriorAuth:Identity:TokenEndpoint"]
            ?? throw new InvalidOperationException("PriorAuth:Identity:TokenEndpoint is required to publish events.");
        var secret = configuration["PriorAuth:Events:PublisherClientSecret"]
            ?? throw new InvalidOperationException("PriorAuth:Events:PublisherClientSecret is required.");
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = "events-publisher",
                ["client_secret"] = secret
            })
        };
        using var tokenResponse = await httpClientFactory.CreateClient("PriorAuthIdentity")
            .SendAsync(tokenRequest, cancellationToken);
        tokenResponse.EnsureSuccessStatusCode();
        using var body = await JsonDocument.ParseAsync(
            await tokenResponse.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var token = body.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("The identity provider returned no access token.");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}
