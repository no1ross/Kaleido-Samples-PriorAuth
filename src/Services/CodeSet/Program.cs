using Kaleido.Samples.PriorAuth.Queryable;
using Kaleido.Samples.PriorAuth.Compliance;
using Kaleido;
using Kaleido.Hosting.AspNet;
using Kaleido.Server;
using Kaleido.Observability.OpenTelemetry;
using Kaleido.Samples.PriorAuth;
using Kaleido.Samples.PriorAuth.Auth;
using Kaleido.Samples.PriorAuth.CodeSet.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var codeSetConnectionString =
    builder.Configuration.GetConnectionString("CodeSet")
    ?? throw new Kaleido.Exceptions.KaleidoConfigurationException(PriorAuthErrorCodes.MissingConnectionString, "ConnectionStrings:CodeSet is required.");

builder.Services.AddDbContext<CodeSetDbContext>(
    options => options.UseSqlite(codeSetConnectionString));


// OIDC bearer authentication; local Keycloak is the sample identity provider.
builder.Services.AddPriorAuthOidc(builder.Configuration);
// The browser reads idempotency, Registry and correlation headers across origins (#396).
builder.Services.AddPriorAuthBrowserCors();
builder.Services.AddDevSwagger();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<CodeSetDbContext>();

builder.Services.AddHttpClient("PriorAuthIdentity");
builder.Services.AddTransient<EventPublisherAuthHandler>();
builder.Services.AddHttpClient("PriorAuthEventCollector", client =>
    client.BaseAddress = new Uri(
        builder.Configuration["Services:EventCollector:BaseUrl"]
        ?? "https://localhost:8086")).AddHttpMessageHandler<EventPublisherAuthHandler>();

builder.Services.AddKaleido(builder.Configuration, new()
{
    ServiceName = "codeset",
    ServiceVersion = "1",
    Assemblies = new System.Reflection.Assembly[] { typeof(Program).Assembly, typeof(CodeSetDbContext).Assembly },
    TypeFilter = type => type.Namespace?.StartsWith("Kaleido.Samples.PriorAuth.CodeSet", StringComparison.Ordinal) ?? false,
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
    .AddPriorAuthStores("CodeSetProcess")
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

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseDevSwaggerUI();
}


// Kaleido's stores (process state, idempotency, outbox): created when the database is new.
await app.Services.EnsurePriorAuthStoresCreatedAsync();

app.Run();
