using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Kaleido.Queryable;

namespace Kaleido.Samples.PriorAuth.CodeSet.Queryable.ViewSources.Parameters;

public sealed class HistoricalProcedureCodeParameters : IQueryParameters
{
    [Required]
    [Description("The date of service on which the procedure code must be active.")]
    public DateOnly? DateOfService { get; init; }
}
