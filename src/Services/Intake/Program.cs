using Kaleido.Samples.PriorAuth.Audit;
using Kaleido.Samples.PriorAuth.Compliance;
using Kaleido;
using Kaleido.Exceptions;
using Kaleido.Hosting.AspNet;
using Kaleido.Server;
using Kaleido.Clients;
using Kaleido.Transport.Client.Registration;
using Kaleido.Observability.OpenTelemetry;
using Kaleido.Provider.SQLite;
using Kaleido.Samples.PriorAuth;
using Kaleido.Samples.PriorAuth.Auth;
using Kaleido.Samples.PriorAuth.Intake.Data;
using Kaleido.Samples.PriorAuth.Intake.Process.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var intakeConnectionString =
    builder.Configuration.GetConnectionString("Intake")
    ?? throw new KaleidoConfigurationException(
        PriorAuthErrorCodes.MissingConnectionString,
        "ConnectionStrings:Intake is required.");

// Who created and last changed each row, through which application, and when (Common/Audit).
builder.Services.AddPriorAuthAuditing();
builder.Services.AddDbContext<IntakeDbContext>(
    (services, options) => options.UseSqlite(intakeConnectionString).UseAuditing(services));

builder.Services.AddScoped<MemberDetailsClient>();
builder.Services.AddScoped<ProcedureCodeClient>();
builder.Services.AddScoped<ProductCodeMappingClient>();
builder.Services.AddScoped<HistoryClient>();

// OIDC bearer authentication; outgoing Kaleido calls get their tokens from
// OAuthTokenExchangeHandler (registered on the Kaleido builder below).
builder.Services.AddPriorAuthOidc(builder.Configuration);
builder.Services.AddHttpClient("PriorAuthIdentity");
// The browser reads idempotency, Registry and correlation headers across origins (#396).
builder.Services.AddPriorAuthBrowserCors();
builder.Services.AddDevSwagger();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<IntakeDbContext>()
    .AddDbContextCheck<SqliteKaleidoContextDbContext>("kaleido-sqlite-context-store");

builder.Services.AddTransient<EventPublisherAuthHandler>();
builder.Services.AddHttpClient("PriorAuthEventCollector", client =>
    client.BaseAddress = new Uri(
        builder.Configuration["Services:EventCollector:BaseUrl"]
        ?? "https://localhost:8086")).AddHttpMessageHandler<EventPublisherAuthHandler>();

builder.Services.AddKaleido(builder.Configuration, new()
{
    ServiceName = "intake",
    ServiceVersion = "1",
    Assemblies = new[] { typeof(Program).Assembly, typeof(IntakeDbContext).Assembly },
    TypeFilter = type => type.Namespace?.StartsWith("Kaleido.Samples.PriorAuth.Intake", StringComparison.Ordinal) ?? false,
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
    // Process state, Kaleido's outbox and idempotent requests in one SQLite database: a step's state
    // and its event commit together (ADR 0023); a relay publishes its events (Common/PriorAuthStores).
    .AddPriorAuthStores("IntakeProcess")
    // Events: PHI erased, PII kept; logs are configured separately (ADR 0025).
    .AddPriorAuthEventRedaction()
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

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext =
        scope.ServiceProvider.GetRequiredService<IntakeDbContext>();
    var processDbContext =
        scope.ServiceProvider.GetRequiredService<SqliteKaleidoContextDbContext>();

    await dbContext.Database.EnsureCreatedAsync();
    await processDbContext.Database.EnsureCreatedAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseDevSwaggerUI();
}

app.Run();
