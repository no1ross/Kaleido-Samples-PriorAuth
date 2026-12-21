using System.Net.Http.Headers;
using System.Text.Json;
using Kaleido.Transport.Client.Calls;
using Microsoft.Extensions.Configuration;

namespace Kaleido.Samples.PriorAuth.Auth;

public sealed class OAuthTokenExchangeHandler(IConfiguration configuration, IHttpClientFactory httpClientFactory)
    : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var call = KaleidoCallContext.Of(request);
        if (call.Purpose == KaleidoCallPurpose.OnBehalfOfCaller && call.Caller is null)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var clientId = configuration["PriorAuth:Identity:ClientId"]
            ?? throw new InvalidOperationException("PriorAuth:Identity:ClientId is required for outbound calls.");
        var clientSecret = configuration["PriorAuth:Identity:ClientSecret"]
            ?? throw new InvalidOperationException("PriorAuth:Identity:ClientSecret is required for outbound calls.");
        var endpoint = configuration["PriorAuth:Identity:TokenEndpoint"]
            ?? throw new InvalidOperationException("PriorAuth:Identity:TokenEndpoint is required for outbound calls.");

        var fields = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret
        };
        if (call.Purpose == KaleidoCallPurpose.OnBehalfOfCaller)
        {
            if (!AuthenticationHeaderValue.TryParse(call.CallerAuthorization, out var inbound) ||
                !string.Equals(inbound.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(inbound.Parameter))
            {
                throw new InvalidOperationException("An authenticated user's bearer token is required for exchange.");
            }

            fields["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange";
            fields["subject_token"] = inbound.Parameter;
            fields["subject_token_type"] = "urn:ietf:params:oauth:token-type:access_token";
            var target = configuration.GetSection("Kaleido:Client:Targets").GetChildren()
                .FirstOrDefault(entry =>
                    Uri.TryCreate(entry["BaseUrl"], UriKind.Absolute, out var origin) &&
                    request.RequestUri?.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority));
            fields["audience"] = target?["ServiceName"]
                ?? throw new InvalidOperationException("The outbound service has no configured token audience.");
        }
        else
        {
            fields["grant_type"] = "client_credentials";
        }

        using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new FormUrlEncodedContent(fields)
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
