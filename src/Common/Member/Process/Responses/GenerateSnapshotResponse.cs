using System.ComponentModel;

namespace Kaleido.Samples.PriorAuth.Member.Process.Responses;

public sealed record GenerateSnapshotResponse
{
    [Description("The identifier of the member snapshot generated for this request.")]
    public required Guid MemberSnapshotId { get; init; }
}
