using Kaleido.Samples.PriorAuth.CodeSet.Data;
using Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;
using Kaleido.Samples.PriorAuth.Seeder.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Kaleido.Samples.PriorAuth.Seeder.CodeSet;

internal sealed class CodeSetSeeder(
    ServiceProjectContextFactory projectContextFactory)
    : IDomainSeeder
{
    public SupportedDomain Domain => SupportedDomain.CodeSet;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var assets = LoadAssets();
        var codes = HcpcsHistory.Load(Path.Join(AppContext.BaseDirectory, "assets", "codeset", "hcpcs-history.zip"));

        await using var provider =
            projectContextFactory.CreateSqliteDbContextProvider<CodeSetDbContext>(
                connectionString: "Data Source=codeset.db");

        await using var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CodeSetDbContext>();

        await dbContext.Database.EnsureDeletedAsync(cancellationToken);
        await dbContext.Database.EnsureCreatedAsync(cancellationToken);

        dbContext.MedicalSpecialties.AddRange(assets.Specialties);
        dbContext.DiagnosisCodes.AddRange(assets.DiagnosisCodes);
        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var batch in codes.Chunk(250))
        {
            dbContext.ProcedureCodes.AddRange(batch);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
        }
    }

    private static CodeSetSeedAssets LoadAssets()
    {
        const string basePath = "codeset";
        var enumOptions = JsonAssetLoader.CreateEnumJsonOptions();

        return new CodeSetSeedAssets
        {
            DiagnosisCodes = JsonAssetLoader.Load<List<DiagnosisCode>>(Path.Join(basePath, "diagnosis-codes.json"), enumOptions),
            Specialties = JsonAssetLoader.Load<List<MedicalSpecialty>>(Path.Join(basePath, "specialties.json"))
        };
    }
}
