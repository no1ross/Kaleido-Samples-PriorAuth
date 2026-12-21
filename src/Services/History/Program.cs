using Kaleido.Samples.PriorAuth.Audit;
using Kaleido.Samples.PriorAuth.Queryable;
using Kaleido.Samples.PriorAuth.Compliance;
using Kaleido;
using Kaleido.Exceptions;
using Kaleido.Hosting.AspNet;
using Kaleido.Server;
using Kaleido.Observability.OpenTelemetry;
using Kaleido.Samples.PriorAuth;
using Kaleido.Samples.PriorAuth.Auth;
using Kaleido.Samples.PriorAuth.History.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var historyConnectionString =
    builder.Configuration.GetConnectionString("History")
    ?? throw new KaleidoConfigurationException(
        PriorAuthErrorCodes.MissingConnectionString,
        "ConnectionStrings:History is required.");

// Who created and last changed each row, through which application, and when (Common/Audit).
builder.Services.AddPriorAuthAuditing();
builder.Services.AddDbContext<HistoryDbContext>(
    (services, options) => options.UseSqlite(historyConnectionString).UseAuditing(services));

// OIDC bearer authentication; local Keycloak is the sample identity provider.
builder.Services.AddPriorAuthOidc(builder.Configuration);
// The browser reads idempotency, Registry and correlation headers across origins (#396).
builder.Services.AddPriorAuthBrowserCors();
builder.Services.AddDevSwagger();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<HistoryDbContext>();

builder.Services.AddHttpClient("PriorAuthIdentity");
builder.Services.AddTransient<EventPublisherAuthHandler>();
builder.Services.AddHttpClient("PriorAuthEventCollector", client =>
    client.BaseAddress = new Uri(
        builder.Configuration["Services:EventCollector:BaseUrl"]
        ?? "https://localhost:8086")).AddHttpMessageHandler<EventPublisherAuthHandler>();

builder.Services.AddKaleido(builder.Configuration, new()
{
    ServiceName = "history",
    ServiceVersion = "1",
    Assemblies = new System.Reflection.Assembly[] { typeof(Program).Assembly, typeof(HistoryDbContext).Assembly },
    TypeFilter = type => type.Namespace?.StartsWith("Kaleido.Samples.PriorAuth.History", StringComparison.Ordinal) ?? false,
})
    .AddHosting(new()
    {
        Server = new()
        {
            AuthorizationMode = KaleidoAuthorizationMode.ZeroTrust,
            DefaultAuthorization = new(DevAuthPolicies.AuthenticatedUser, []),
        },
        // Sample: return framework diagnostics (e.g. pro_step_not_available) in frameworkMessages.
        Process = new() { IncludeFrameworkMessages = true },
        LocalReaderPolicy = DevAuthPolicies.LocalRegistryReader,
    })
    .AddPriorAuthStores("HistoryProcess")
    // Events: PHI erased, PII kept; logs are configured separately (ADR 0025).
    .AddPriorAuthEventRedaction()
    // Full pages are counted with one SELECT COUNT(*) (EF Core's operators, #352).
    .AddPriorAuthEfCoreQueries()
    .AddOpenTelemetry();

var app = builder.Build();

app.UseCors("AllowAll");

app.MapHealthChecks("/health");

app.UsePriorAuthOidc();

app.MapKaleido();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext =
        scope.ServiceProvider.GetRequiredService<HistoryDbContext>();

    await dbContext.Database.EnsureCreatedAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseDevSwaggerUI();
}

// Kaleido's stores (process state, idempotency, outbox): created when the database is new.
await app.Services.EnsurePriorAuthStoresCreatedAsync();

app.Run();
