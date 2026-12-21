namespace Kaleido.Samples.PriorAuth.Auth;

public sealed class OidcBackchannelHandler(Uri issuerOrigin, Uri backchannelOrigin) : DelegatingHandler(new HttpClientHandler
{
    AllowAutoRedirect = false
})
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri;
        if (uri is not null && uri.GetLeftPart(UriPartial.Authority) == issuerOrigin.GetLeftPart(UriPartial.Authority))
        {
            request.RequestUri = new Uri(backchannelOrigin, uri.PathAndQuery);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
