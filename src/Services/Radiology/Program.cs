using Kaleido.Samples.PriorAuth.Audit;
using Kaleido.Samples.PriorAuth.Queryable;
using Kaleido.Samples.PriorAuth.Compliance;
using Kaleido;
using Kaleido.Exceptions;
using Kaleido.Hosting.Http;
using Kaleido.Server;
using Kaleido.Clients.Http;
using Kaleido.Http.Client.Registration;
using Kaleido.Observability.OpenTelemetry;
using Kaleido.Provider.SQLite;
using Kaleido.Samples.PriorAuth;
using Kaleido.Samples.PriorAuth.Auth;
using Kaleido.Samples.PriorAuth.Clinical;
using Kaleido.Samples.PriorAuth.Questionnaires;
using Kaleido.Samples.PriorAuth.Radiology.Data;
using Kaleido.Samples.PriorAuth.Radiology.Process.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var radiologyConnectionString =
    builder.Configuration.GetConnectionString("Radiology")
    ?? throw new KaleidoConfigurationException(
        PriorAuthErrorCodes.MissingConnectionString,
        "ConnectionStrings:Radiology is required.");

// Who created and last changed each row, through which application, and when (Common/Audit).
builder.Services.AddPriorAuthAuditing();
builder.Services.AddDbContext<RadiologyDbContext>(
    (services, options) => options.UseSqlite(radiologyConnectionString).UseAuditing(services));

builder.Services.AddScoped<IMemberEligibilityService, MemberEligibilityService>();
builder.Services.AddScoped<MemberDetailsClient>();
builder.Services.AddScoped<ProcedureCodeClient>();
builder.Services.AddScoped<ProcedureModalityClient>();
builder.Services.AddScoped<MriProcedureCodeResolverClient>();
builder.Services.AddScoped<ConfiguredInformationRequests>();
builder.Services.AddScoped<ConfiguredQuestionnaireClient>();
builder.Services.AddScoped<RadiologyClinicalReview>();

// Who decides the clinical questions is configuration: the business's pathways in the
// Configuration service (default) or a third-party criteria service (simulated here).
if (string.Equals(builder.Configuration["Clinical:Provider"], "SimulatedCriteriaService", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddScoped<IClinicalQuestionProvider, SimulatedCriteriaServiceProvider>();
}
else
{
    builder.Services.AddScoped<IClinicalQuestionProvider, ConfiguredClinicalPathwayProvider>();
}
builder.Services.AddScoped<RequestingProviderSearchClient>();
builder.Services.AddScoped<HistoryClient>();


// Dev-token auth (sample stand-in for a real IdP); outgoing Kaleido calls get their tokens from
// DevTokenExchangeHandler (registered on the Kaleido builder below).
builder.Services.AddDevAuth();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader()
            // The UI reads the idempotency headers of execute answers across origins (#396).
            .WithExposedHeaders("Retry-After", "Idempotent-Replayed");
    });
});
builder.Services.AddDevSwagger();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<RadiologyDbContext>()
    .AddDbContextCheck<SqliteKaleidoContextDbContext>("kaleido-sqlite-context-store");

builder.Services.AddHttpClient("PriorAuthEventCollector", client =>
    client.BaseAddress = new Uri(
        builder.Configuration["Services:EventCollector:BaseUrl"]
        ?? "http://localhost:8086"));

builder.Services.AddKaleido(builder.Configuration, new()
{
    ServiceName = "radiology",
    ServiceVersion = "1",
    Assemblies = [typeof(Program).Assembly, typeof(RadiologyDbContext).Assembly],
    TypeFilter = type => type.Namespace?.StartsWith("Kaleido.Samples.PriorAuth.Radiology", StringComparison.Ordinal) ?? false,
})
    .AddHttpHosting(new()
    {
        Server = new()
        {
            AuthorizationMode = KaleidoAuthorizationMode.ZeroTrust,
            DefaultAuthorization = new(null, ["radiology"]),
        },
        // Sample: return framework diagnostics (e.g. pro_step_not_available) in frameworkMessages.
        ProcessHttp = new() { IncludeFrameworkMessages = true },
        LocalReaderPolicy = DevAuthPolicies.LocalRegistryReader,
    })
    // Process state, Kaleido's outbox and idempotent requests in one SQLite database: a step's state
    // and its event commit together (ADR 0023); a relay publishes its events (Common/PriorAuthStores).
    .AddPriorAuthStores("RadiologyProcess")
    // Events: PHI erased, PII kept; logs are configured separately (ADR 0025).
    .AddPriorAuthEventRedaction()
    // Full pages are counted with one SELECT COUNT(*) (EF Core's operators, #352).
    .AddPriorAuthEfCoreQueries()
    .AddHttpClients()
    // Outgoing calls (Kaleido:OnBehalfOfCalls = Exchange): a dev token exchanged for the caller (user +
    // roles + this service as actor), the service's own token for its own calls (no1ross/Kaleido#574).
    .AddKaleidoClientHandler<DevTokenExchangeHandler>()
    .AddOpenTelemetry();

var app = builder.Build();

app.UseCors("AllowAll");

app.MapHealthChecks("/health");

app.UseDevAuth();

app.MapKaleido();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext =
        scope.ServiceProvider.GetRequiredService<RadiologyDbContext>();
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
