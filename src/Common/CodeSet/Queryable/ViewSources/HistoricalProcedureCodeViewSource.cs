using Kaleido.Queryable;
using Kaleido.Samples.PriorAuth.CodeSet.Queryable.Contexts;
using Kaleido.Samples.PriorAuth.CodeSet.Queryable.ContextSources;
using Kaleido.Samples.PriorAuth.CodeSet.Queryable.ViewSources.Parameters;

namespace Kaleido.Samples.PriorAuth.CodeSet.Queryable.ViewSources;

[QueryView(DisplayName = "Procedure Code on Date", Description = "The procedure description and validity on a date of service.", DefaultSortField = nameof(ProcedureCodeQueryContext.CodeValue))]
[Pageable(DefaultSize = 25, MaxSize = 100)]
internal sealed class HistoricalProcedureCodeViewSource
    : IQueryViewSource<HistoricalProcedureCodeQueryContextSource, ProcedureCodeQueryContext,
        ProcedureCodeQueryContext, HistoricalProcedureCodeParameters>
{
    public IQueryable<ProcedureCodeQueryContext> CreateView(
        IQueryable<ProcedureCodeQueryContext> query, QueryExecutionContext executionContext) => query;
}
