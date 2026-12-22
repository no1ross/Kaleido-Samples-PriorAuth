namespace Kaleido.Samples.PriorAuth.CodeSet.Data.Entities;

public sealed class ProcedureCode
{
    public Guid ProcedureCodeId { get; set; }

    public string CodeValue { get; set; } = string.Empty;

    public ProcedureCodeSystem CodeSystem { get; set; }

    public DateOnly AddedDate { get; set; }

    public bool RequiresAuthorization { get; set; }

    public ICollection<ProcedureCodeValidity> ValidityPeriods { get; set; } = new List<ProcedureCodeValidity>();

    public ICollection<ProcedureCodeRevision> Revisions { get; set; } = new List<ProcedureCodeRevision>();

    public ICollection<ProcedureCodeSpecialtyAssignment> SpecialtyAssignments { get; set; } = new List<ProcedureCodeSpecialtyAssignment>();

    public ICollection<ProcedureCodeGrouperAssignment> GrouperAssignments { get; set; } = new List<ProcedureCodeGrouperAssignment>();
}
