using Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kaleido.Samples.PriorAuth.CodeSet.Data.Configurations;

internal sealed class ProcedureCodeConfiguration : IEntityTypeConfiguration<ProcedureCode>
{
    public void Configure(EntityTypeBuilder<ProcedureCode> builder)
    {
        builder.HasKey(x => x.ProcedureCodeId);

        builder.Property(x => x.CodeValue)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.CodeSystem)
            .HasConversion<string>();

        builder.HasIndex(x => new { x.CodeSystem, x.CodeValue })
            .IsUnique();
    }
}
