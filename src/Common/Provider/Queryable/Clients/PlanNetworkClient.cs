using Kaleido.Queryable.Client;
using Kaleido.Queryable.Query;
using Kaleido.Samples.PriorAuth.ReferenceData.Queryable.Contexts;

namespace Kaleido.Samples.PriorAuth.Provider.Queryable.Clients;

public sealed class PlanNetworkClient(
    IKaleidoQueryableClientFactory queryableClientFactory)
{
    public async Task<IReadOnlySet<Guid>> GetNetworkIdsByPlanIdAsync(
        string planId,
        CancellationToken cancellationToken)
    {
        var result = await queryableClientFactory
            .GetClient("referencedata", "1")
            .QuerySourceAsync<PlanQueryContext>(
                "PlanQueryContextSource",
                new QueryRequest(new QueryBody(
                    SearchText: planId,
                    Page: new QueryPage(1, 0))),
                cancellationToken);

        return result.Results
            .SelectMany(x => x.NetworkIds)
            .ToHashSet();
    }
}
