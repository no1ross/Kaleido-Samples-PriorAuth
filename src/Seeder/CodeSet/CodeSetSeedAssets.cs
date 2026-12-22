using Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;

namespace Kaleido.Samples.PriorAuth.Seeder.CodeSet;

internal sealed class CodeSetSeedAssets
{
    public required List<DiagnosisCode> DiagnosisCodes { get; init; }

    public required List<MedicalSpecialty> Specialties { get; init; }

}
