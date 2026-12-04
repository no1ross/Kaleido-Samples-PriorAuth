using Kaleido.Queryable;
using Kaleido.Queryable.Client;
using Kaleido.Queryable.Query;
using Kaleido.Samples.PriorAuth.Configuration.Queryable.Contexts;

namespace Kaleido.Samples.PriorAuth.Radiology.Process.Services;

public sealed class ProcedureModalityClient(
    IKaleidoQueryableClientFactory queryableClientFactory)
{
    public async Task<ProcedureModality> DetermineModalityAsync(
        string codeValue,
        ProcedureCodeSystem codeSystem,
        CancellationToken cancellationToken)
    {
        if (!int.TryParse(codeValue, out var numericCode))
        {
            return ProcedureModality.Unknown;
        }

        var result = await queryableClientFactory
            .GetClient("configuration", "1")
            .QuerySourceAsync<ProcedureModalityRuleQueryContext>(
                "ProcedureModalityRuleQueryContextSource",
                new QueryRequest(new QueryBody(
                    Filter: QueryFilterNode.CreateCondition("codeSystem", FilterOperator.Equals, codeSystem))),
                cancellationToken);

        var rule = result.Results.SingleOrDefault(x =>
            numericCode >= x.CodeRangeStart &&
            numericCode <= x.CodeRangeEnd);

        return rule?.Modality ?? ProcedureModality.Unknown;
    }
}
