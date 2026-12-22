namespace Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;

public sealed class ProcedureCodeRevision
{
    public Guid ProcedureCodeRevisionId { get; set; }

    public Guid ProcedureCodeId { get; set; }

    public ProcedureCode ProcedureCode { get; set; } = null!;

    public DateOnly EffectiveFrom { get; set; }

    public DateOnly? EffectiveThrough { get; set; }

    public string ShortDescription { get; set; } = string.Empty;

    public string LongDescription { get; set; } = string.Empty;

    public string ActionCode { get; set; } = string.Empty;

    public DateOnly SourceRelease { get; set; }
}
