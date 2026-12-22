using Kaleido.Exceptions;
using Kaleido.Queryable;
using Kaleido.Samples.PriorAuth.CodeSet.Data;
using Kaleido.Samples.PriorAuth.CodeSet.Queryable.Contexts;
using Kaleido.Samples.PriorAuth.CodeSet.Queryable.ViewSources.Parameters;
using Kaleido.Samples.PriorAuth.Compliance;

namespace Kaleido.Samples.PriorAuth.CodeSet.Queryable.ContextSources;

[QuerySource(
    DisplayName = "Historical Procedure Codes",
    Description = "Procedure codes active on a requested date of service, including expired codes.",
    Source = "Prior Authorization Code Set",
    DefaultSortField = nameof(ProcedureCodeQueryContext.CodeValue))]
[Pageable(DefaultSize = 25, MaxSize = 100)]
internal sealed class HistoricalProcedureCodeQueryContextSource(CodeSetDbContext dbContext)
    : IQuerySource<ProcedureCodeQueryContext>
{
    public IQueryable<ProcedureCodeQueryContext> CreateQuery(QueryExecutionContext executionContext)
    {
        var date = executionContext.TryGetViewParameters<HistoricalProcedureCodeParameters>()?.DateOfService
            ?? throw new KaleidoValidationException(PriorAuthErrorCodes.QueryParametersRequired, "DateOfService is required for historical procedure codes.");
        return ProcedureCodeQueries.ForDate(dbContext, date);
    }
}
