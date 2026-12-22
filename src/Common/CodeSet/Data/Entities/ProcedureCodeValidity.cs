namespace Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;

public sealed class ProcedureCodeValidity
{
    public Guid ProcedureCodeValidityId { get; set; }

    public Guid ProcedureCodeId { get; set; }

    public ProcedureCode ProcedureCode { get; set; } = null!;

    public DateOnly ValidFrom { get; set; }

    public DateOnly? ValidThrough { get; set; }

    public bool IsInferred { get; set; }
}
