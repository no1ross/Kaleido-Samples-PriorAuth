using Kaleido.Samples.PriorAuth.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace Kaleido.Samples.PriorAuth.FunctionalTests.Hosting;

/// <summary>
/// One sample host run in-process with its Development settings (the localhost ports the hosts
/// call each other on), its databases in the test run's data folder, and every outgoing HTTP call
/// routed to the host on that port (<see cref="HostRouter"/>).
/// </summary>
public interface IPriorAuthHost : IDisposable
{
    int Port { get; }

    TestServer Server { get; }

    IServiceProvider Services { get; }

    HttpClient CreateClient();
}

public sealed class PriorAuthHost<TEntryPoint>(
    int port,
    IReadOnlyDictionary<string, string> settings,
    PriorAuthHosts hosts)
    : WebApplicationFactory<TEntryPoint>, IPriorAuthHost
    where TEntryPoint : class
{
    public int Port => port;

    IServiceProvider IPriorAuthHost.Services => Services;

    HttpClient IPriorAuthHost.CreateClient() => CreateClient();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development").UseUrls($"https://localhost:{port}");

        // UseSetting, not ConfigureAppConfiguration: the hosts read their connection strings before Build.
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IHttpMessageHandlerBuilderFilter>(new RouteToHosts(hosts));
            services.AddDevAuth();
        });
    }

    private sealed class RouteToHosts(PriorAuthHosts hosts) : IHttpMessageHandlerBuilderFilter
    {
        public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next) =>
            builder =>
            {
                next(builder);
                builder.PrimaryHandler = new HostRouter(hosts);
            };
    }
}

/// <summary>
/// Sends a request to the in-process host listening on the request's port. Only localhost: the
/// Development settings name every host there, so another host (a container address) is a mistake.
/// </summary>
public sealed class HostRouter(PriorAuthHosts hosts) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not { Host: "localhost", Port: var port })
        {
            throw new InvalidOperationException($"{request.RequestUri} is not a localhost address: the Development settings call every host on localhost.");
        }

        if (port == 8180 && request.RequestUri.AbsolutePath.EndsWith("/protocol/openid-connect/token", StringComparison.Ordinal))
        {
            return await TestIdentityTokenAsync(request, cancellationToken);
        }

        return await hosts.InvokerFor(port).SendAsync(request, cancellationToken);
    }

    private static async Task<HttpResponseMessage> TestIdentityTokenAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = await request.Content!.ReadAsStringAsync(cancellationToken);
        var fields = body.Split('&').Select(part => part.Split('=', 2))
            .ToDictionary(part => Uri.UnescapeDataString(part[0]), part => Uri.UnescapeDataString(part[1]));
        var clientId = fields["client_id"];
        var token = fields["grant_type"] == "client_credentials"
            ? DevTokenIssuer.IssueServiceToken(clientId, DevTokenIssuer.DefaultKey)
            : DevTokenIssuer.TryValidate(fields["subject_token"], DevTokenIssuer.DefaultKey, out var user) && user is not null
                ? DevTokenIssuer.Issue(user.Name, user.Roles, DevTokenIssuer.DefaultKey, actor: clientId)
                : null;
        return token is null
            ? new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized)
            : new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = System.Net.Http.Json.JsonContent.Create(new { access_token = token })
            };
    }
}
