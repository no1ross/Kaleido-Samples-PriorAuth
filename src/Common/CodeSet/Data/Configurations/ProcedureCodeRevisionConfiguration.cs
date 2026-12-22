using Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kaleido.Samples.PriorAuth.CodeSet.Data.Configurations;

internal sealed class ProcedureCodeRevisionConfiguration : IEntityTypeConfiguration<ProcedureCodeRevision>
{
    public void Configure(EntityTypeBuilder<ProcedureCodeRevision> builder)
    {
        builder.HasKey(x => x.ProcedureCodeRevisionId);
        builder.Property(x => x.ShortDescription).HasMaxLength(250).IsRequired();
        builder.Property(x => x.LongDescription).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.ActionCode).HasMaxLength(1).IsRequired();
        builder.HasIndex(x => new { x.ProcedureCodeId, x.EffectiveFrom }).IsUnique();
        builder.HasOne(x => x.ProcedureCode)
            .WithMany(x => x.Revisions)
            .HasForeignKey(x => x.ProcedureCodeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
