using Kaleido.Samples.PriorAuth.Queryable;
using Kaleido.Samples.PriorAuth.Compliance;
using Kaleido;
using Kaleido.Exceptions;
using Kaleido.Hosting.AspNet;
using Kaleido.Server;
using Kaleido.Clients;
using Kaleido.Transport.Client.Registration;
using Kaleido.Observability.OpenTelemetry;
using Kaleido.Samples.PriorAuth;
using Kaleido.Samples.PriorAuth.Auth;
using Kaleido.Samples.PriorAuth.Provider.Data;
using Kaleido.Samples.PriorAuth.Provider.Queryable.Clients;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var providerConnectionString =
    builder.Configuration.GetConnectionString("Provider")
    ?? throw new KaleidoConfigurationException(
        PriorAuthErrorCodes.MissingConnectionString,
        "ConnectionStrings:Provider is required.");

builder.Services.AddDbContext<ProviderSearchDbContext>(
    options => options.UseSqlite(providerConnectionString));

builder.Services.AddScoped<PlanNetworkClient>();

// OIDC bearer authentication; outgoing Kaleido calls get their tokens from
// OAuthTokenExchangeHandler (registered on the Kaleido builder below).
builder.Services.AddPriorAuthOidc(builder.Configuration);
builder.Services.AddHttpClient("PriorAuthIdentity");
// The browser reads idempotency, Registry and correlation headers across origins (#396).
builder.Services.AddPriorAuthBrowserCors();
builder.Services.AddDevSwagger();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ProviderSearchDbContext>();

builder.Services.AddTransient<EventPublisherAuthHandler>();
builder.Services.AddHttpClient("PriorAuthEventCollector", client =>
    client.BaseAddress = new Uri(
        builder.Configuration["Services:EventCollector:BaseUrl"]
        ?? "https://localhost:8086")).AddHttpMessageHandler<EventPublisherAuthHandler>();

builder.Services.AddKaleido(builder.Configuration, new()
{
    ServiceName = "provider",
    ServiceVersion = "1",
    Assemblies = new System.Reflection.Assembly[] { typeof(Program).Assembly, typeof(ProviderSearchDbContext).Assembly },
    TypeFilter = type => type.Namespace?.StartsWith("Kaleido.Samples.PriorAuth.Provider", StringComparison.Ordinal) ?? false,
})
    .AddHosting(new()
    {
        Server = new()
        {
            AuthorizationMode = KaleidoAuthorizationMode.ZeroTrust,
            DefaultAuthorization = new(DevAuthPolicies.InternalCaller, []),
        },
        // Sample: return framework diagnostics (e.g. pro_step_not_available) in frameworkMessages.
        Process = new() { IncludeFrameworkMessages = true },
        LocalReaderPolicy = DevAuthPolicies.LocalRegistryReader,
    })
    .AddPriorAuthStores("ProviderProcess")
    // Events: PHI erased, PII kept; logs are configured separately (ADR 0025).
    .AddPriorAuthEventRedaction()
    // Full pages are counted with one SELECT COUNT(*) (EF Core's operators, #352).
    .AddPriorAuthEfCoreQueries()
    .AddClients()
    // Outgoing calls (Kaleido:OnBehalfOfCalls = Exchange): an OAuth exchange preserves the user
    // while azp names this service; client credentials authorize service-owned calls (no1ross/Kaleido#574).
    .AddKaleidoClientHandler<OAuthTokenExchangeHandler>()
    .AddOpenTelemetry();

var app = builder.Build();

app.UseCors("AllowAll");

app.MapHealthChecks("/health");
app.UsePriorAuthOidc();

app.MapKaleido();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseDevSwaggerUI();
}

// Kaleido's stores (process state, idempotency, outbox): created when the database is new.
await app.Services.EnsurePriorAuthStoresCreatedAsync();

app.Run();
