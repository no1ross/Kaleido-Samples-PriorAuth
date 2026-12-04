using Kaleido.Queryable;
using Kaleido.Queryable.Client;
using Kaleido.Queryable.Query;
using Kaleido.Samples.PriorAuth.Configuration.Queryable.Contexts;

namespace Kaleido.Samples.PriorAuth.Radiology.Process.Services;

public sealed class MriProcedureCodeResolverClient(
    IKaleidoQueryableClientFactory queryableClientFactory)
{
    public async Task<MriProcedureCodeRuleQueryContext?> ResolveAsync(
        string selectedCodeValue,
        ProcedureCodeSystem selectedCodeSystem,
        MriBodyPart bodyPart,
        Laterality laterality,
        ContrastOption contrast,
        CancellationToken cancellationToken)
    {
        var result = await queryableClientFactory
            .GetClient("configuration", "1")
            .QuerySourceAsync<MriProcedureCodeRuleQueryContext>(
                "MriProcedureCodeRuleQueryContextSource",
                new QueryRequest(new QueryBody(
                    Filter: QueryFilterNode.CreateGroup(
                        LogicalOperator.And,
                        QueryFilterNode.CreateCondition("selectedCodeSystem", FilterOperator.Equals, selectedCodeSystem),
                        QueryFilterNode.CreateCondition("selectedCodeValue", FilterOperator.Equals, selectedCodeValue),
                        QueryFilterNode.CreateCondition("bodyPart", FilterOperator.Equals, bodyPart),
                        QueryFilterNode.CreateCondition("laterality", FilterOperator.Equals, laterality),
                        QueryFilterNode.CreateCondition("contrast", FilterOperator.Equals, contrast)))),
                cancellationToken);

        return result.Results.SingleOrDefault();
    }
}
