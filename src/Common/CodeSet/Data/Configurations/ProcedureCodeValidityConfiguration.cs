using Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kaleido.Samples.PriorAuth.CodeSet.Data.Configurations;

internal sealed class ProcedureCodeValidityConfiguration : IEntityTypeConfiguration<ProcedureCodeValidity>
{
    public void Configure(EntityTypeBuilder<ProcedureCodeValidity> builder)
    {
        builder.HasKey(x => x.ProcedureCodeValidityId);
        builder.HasIndex(x => new { x.ProcedureCodeId, x.ValidFrom }).IsUnique();
        builder.HasOne(x => x.ProcedureCode)
            .WithMany(x => x.ValidityPeriods)
            .HasForeignKey(x => x.ProcedureCodeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
