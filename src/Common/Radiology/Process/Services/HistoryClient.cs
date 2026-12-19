using Kaleido.Transport.Client.Failures;
using Kaleido.Process;
using Kaleido.Process.Client;
using Kaleido.Samples.PriorAuth.History.Process;
using Kaleido.Samples.PriorAuth.History.Process.Steps;
using Kaleido.Samples.PriorAuth.Radiology.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kaleido.Samples.PriorAuth.Radiology.Process.Services;

/// <summary>
/// Records Radiology's current snapshot of a request in History, read from its prior authorization
/// (call it after the step saved, inside the step's transaction: it shares the step's scoped
/// DbContext). History is the source of truth for finding requests, so a recording that does not
/// complete is an error: it is logged and thrown as <see cref="HistoryNotRecordedException"/>, and
/// the calling step is rolled back and rejected.
/// </summary>
public sealed class HistoryClient(
    RadiologyDbContext dbContext,
    IKaleidoProcessorClientFactory processClientFactory,
    ILogger<HistoryClient> logger)
{
    public async Task RecordAsync(
        Guid processId,
        CancellationToken cancellationToken)
    {
        var priorAuthorization =
            await dbContext.PriorAuthorizations
                .AsNoTracking()
                .Include(x => x.Member)
                .Include(x => x.RequestedServices)
                .Include(x => x.ServicingProvider)
                .SingleAsync(x => x.ProcessId == processId, cancellationToken);

        var primaryService = priorAuthorization.RequestedServices.MinBy(x => x.CreatedUtc);

        await UpsertAsync(
            new UpsertPriorAuthRecordStep
            {
                PriorAuthorizationId = priorAuthorization.PriorAuthorizationId,
                Status = priorAuthorization.Status,
                MemberNumber = priorAuthorization.Member?.MemberNumber ?? string.Empty,
                MemberDisplayName = priorAuthorization.Member?.DisplayName ?? string.Empty,
                DateOfService = priorAuthorization.DateOfService,
                PrimaryProcedureCode = primaryService?.ResolvedCodeValue ?? string.Empty,
                PrimaryProcedureDescription = primaryService?.Description ?? string.Empty,
                ServicingProviderInNetwork = priorAuthorization.ServicingProvider?.IsInNetwork
            },
            processId,
            cancellationToken);
    }

    private async Task UpsertAsync(
        UpsertPriorAuthRecordStep step,
        Guid processId,
        CancellationToken cancellationToken)
    {
        ProcessResult response;

        try
        {
            response = await processClientFactory
                .GetClient("history", "1")
                .ExecuteStepAsync(step, processId, null, cancellationToken);
        }
        catch (KaleidoHttpClientException ex)
        {
            logger.LogError(ex, "History did not record process {ProcessId}: the request failed ({StatusCode}).", processId, ex.StatusCode);

            throw new HistoryNotRecordedException($"History could not be reached: {ex.Message}", ex);
        }

        var outcome = response.Steps.SingleOrDefault(x => x.StepName == nameof(UpsertPriorAuthRecordStep));
        var status = outcome?.ExecutionStatus ?? StepExecutionStatus.Pending;
        if (status != StepExecutionStatus.Completed)
        {
            var reason = string.Join(" ", (outcome?.BusinessMessages.Select(x => x.Message) ?? []).Concat(
                outcome?.RuntimeMessages.Select(x => x.Message) ?? []));

            logger.LogError("History did not record process {ProcessId}: the upsert ended {Status}. {Reason}", processId, status, reason);

            throw new HistoryNotRecordedException($"History did not record the change (status {status}). {reason}".TrimEnd());
        }
    }
}
