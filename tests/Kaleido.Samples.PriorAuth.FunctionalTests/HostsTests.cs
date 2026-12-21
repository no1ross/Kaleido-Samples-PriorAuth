using System.Net;
using Kaleido.Samples.PriorAuth.FunctionalTests.Hosting;

namespace Kaleido.Samples.PriorAuth.FunctionalTests;

public sealed class HostsTests(PriorAuthHosts hosts)
{
    public static TheoryData<string> HostNames =>
        ["ReferenceData", "CodeSet", "Provider", "Member", "Intake", "EventCollector", "Configuration", "Radiology", "History"];

    [Theory]
    [MemberData(nameof(HostNames))]
    public async Task EveryHostIsHealthy(string name)
    {
        var host = (IPriorAuthHost)typeof(PriorAuthHosts).GetProperty(name)!.GetValue(hosts)!;
        using var client = PriorAuthHosts.ClientFor(host);

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"{name} health returned {response.StatusCode}: {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }

    [Theory]
    [InlineData("ReferenceData")]
    [InlineData("CodeSet")]
    [InlineData("Provider")]
    [InlineData("Member")]
    [InlineData("Intake")]
    [InlineData("Configuration")]
    [InlineData("Radiology")]
    [InlineData("History")]
    public async Task LocalRegistryExposesCorrelationAndEtagsToTheBrowser(string name)
    {
        var host = (IPriorAuthHost)typeof(PriorAuthHosts).GetProperty(name)!.GetValue(hosts)!;
        using var client = PriorAuthHosts.ClientFor(host, Persona.Carol);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/registry");
        var processId = Guid.NewGuid().ToString();
        var requestId = Guid.NewGuid().ToString();
        request.Headers.TryAddWithoutValidation("Origin", "http://localhost:4200");
        request.Headers.TryAddWithoutValidation("X-Kaleido-Process-Id", processId);
        request.Headers.TryAddWithoutValidation("X-Kaleido-Request-Id", requestId);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.Headers.ETag);
        Assert.Equal(requestId, response.Headers.GetValues("X-Kaleido-Request-Id").Single());
        Assert.Equal(processId, response.Headers.GetValues("X-Kaleido-Process-Id").Single());
        var exposed = response.Headers.GetValues("Access-Control-Expose-Headers")
            .SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries));
        Assert.Contains("ETag", exposed);
        Assert.Contains("X-Kaleido-Request-Id", exposed);
        Assert.Contains("X-Kaleido-Process-Id", exposed);
    }

    [Fact]
    public async Task AnonymousRequestGetsANewRequestIdInsteadOfItsSuppliedOne()
    {
        using var client = PriorAuthHosts.ClientFor(hosts.Intake);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/registry");
        var supplied = Guid.NewGuid().ToString();
        request.Headers.TryAddWithoutValidation("X-Kaleido-Request-Id", supplied);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(supplied, response.Headers.GetValues("X-Kaleido-Request-Id").Single());
    }

    [Fact]
    public async Task EachServicePublishesItsLocalRegistry()
    {
        using var client = PriorAuthHosts.ClientFor(hosts.Intake, Persona.Carol);

        var response = await client.GetAsync("/registry", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Registry returned {response.StatusCode}: {body}");
        Assert.True(Guid.TryParse(response.Headers.GetValues("X-Kaleido-Request-Id").Single(), out _));
        Assert.Contains("intake", body, StringComparison.Ordinal);
    }
}
