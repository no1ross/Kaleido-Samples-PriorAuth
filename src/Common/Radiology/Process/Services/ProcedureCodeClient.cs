using Kaleido.Queryable;
using Kaleido.Queryable.Client;
using Kaleido.Queryable.Query;
using Kaleido.Samples.PriorAuth.CodeSet.Queryable.Contexts;

namespace Kaleido.Samples.PriorAuth.Radiology.Process.Services;

public sealed class ProcedureCodeClient(
    IKaleidoQueryableClientFactory queryableClientFactory)
{
    public async Task<ProcedureCodeQueryContext?> GetProcedureCodeAsync(
        string codeValue,
        ProcedureCodeSystem codeSystem,
        CancellationToken cancellationToken)
    {
        var result = await queryableClientFactory
            .GetClient("codeset", "1")
            .QuerySourceAsync<ProcedureCodeQueryContext>(
                "ProcedureCodeQueryContextSource",
                new QueryRequest(new QueryBody(
                    SearchText: codeValue,
                    Filter: QueryFilterNode.CreateCondition("codeSystem", FilterOperator.Equals, codeSystem),
                    Page: new QueryPage(25, 0))),
                cancellationToken);

        return result.Results.SingleOrDefault(
            x => string.Equals(x.CodeValue, codeValue, StringComparison.OrdinalIgnoreCase));
    }
}
