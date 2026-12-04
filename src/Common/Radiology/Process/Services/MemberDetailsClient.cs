using Kaleido.Queryable.Client;
using Kaleido.Queryable.Query;
using Kaleido.Samples.PriorAuth.Member.Queryable.ViewSources.Parameters;
using Kaleido.Samples.PriorAuth.Member.Queryable.ViewSources.Views;

namespace Kaleido.Samples.PriorAuth.Radiology.Process.Services;

public sealed class MemberDetailsClient(
    IKaleidoQueryableClientFactory queryableClientFactory)
{
    public async Task<MemberDetailsView?> GetMemberDetailsAsync(
        Guid memberId,
        Guid memberEnrollmentId,
        CancellationToken cancellationToken)
    {
        var result = await queryableClientFactory
            .GetClient("member", "1")
            .QueryViewAsync<MemberDetailsViewParameters, MemberDetailsView>(
                "MemberQueryContextSource",
                "MemberDetailsViewSource",
                new QueryRequest<MemberDetailsViewParameters>(
                    new MemberDetailsViewParameters
                    {
                        MemberId = memberId,
                        MemberEnrollmentId = memberEnrollmentId
                    }),
                cancellationToken);

        return result.Results.SingleOrDefault();
    }
}
