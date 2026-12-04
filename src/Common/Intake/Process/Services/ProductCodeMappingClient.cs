using Kaleido.Queryable;
using Kaleido.Queryable.Client;
using Kaleido.Queryable.Query;
using Kaleido.Samples.PriorAuth.Configuration.Queryable.Contexts;

namespace Kaleido.Samples.PriorAuth.Intake.Process.Services;

public sealed class ProductCodeMappingClient(
    IKaleidoQueryableClientFactory queryableClientFactory)
{
    public async Task<string?> GetProcessorNameAsync(
        string codeValue,
        ProcedureCodeSystem codeSystem,
        CancellationToken cancellationToken)
    {
        var result = await queryableClientFactory
            .GetClient("configuration", "1")
            .QuerySourceAsync<ProductCodeMappingQueryContext>(
                "ProductCodeMappingQueryContextSource",
                new QueryRequest(new QueryBody(
                    Filter: QueryFilterNode.CreateCondition("codeSystem", FilterOperator.Equals, codeSystem))),
                cancellationToken);

        var mapping = result.Results.SingleOrDefault(x =>
            x.CodeValue.Equals(codeValue, StringComparison.OrdinalIgnoreCase));

        return mapping?.ProcessorName;
    }
}
