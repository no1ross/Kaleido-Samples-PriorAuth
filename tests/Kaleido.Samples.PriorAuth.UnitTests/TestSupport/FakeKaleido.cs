using Kaleido.Process.Client;
using Kaleido.Queryable.Client;

namespace Kaleido.Samples.PriorAuth.UnitTests.TestSupport;

/// <summary>
/// Stands in for the Kaleido client factories: each query (client, source, view) answers what the
/// test registered, and each step call is recorded and answered with a canned response.
/// </summary>
public sealed class FakeKaleido : IKaleidoQueryableClientFactory, IKaleidoProcessorClientFactory
{
    private readonly Dictionary<string, Func<object?, object[]>> _queries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<object, ProcessResult>> _steps = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every step sent, with the client it went through.</summary>
    public List<(string Client, object Step, string? Version, Guid? ProcessId)> SentSteps { get; } = [];

    /// <summary>Every query request sent (parameters for a view, the request for a source).</summary>
    public List<(string Client, string Source, object? Request, string? Version)> SentQueries { get; } = [];

    public FakeKaleido View<TParameters, TView>(string client, string source, string view, Func<TParameters?, IEnumerable<TView>> results)
        where TParameters : class
        where TView : class
    {
        _queries[Key(client, source, view)] = request => [.. results(request as TParameters)];
        return this;
    }

    public FakeKaleido Source<TResult>(string client, string source, Func<QueryRequest?, IEnumerable<TResult>> results)
        where TResult : class
    {
        _queries[Key(client, source, null)] = request => [.. results(request as QueryRequest)];
        return this;
    }

    public FakeKaleido Source<TResult>(string client, string source, params TResult[] results)
        where TResult : class =>
        Source<TResult>(client, source, _ => results);

    public FakeKaleido Step<TStep>(string client, Func<TStep, ProcessResult> response)
        where TStep : class
    {
        _steps[Key(client, typeof(TStep).Name, null)] = step => response((TStep)step);
        return this;
    }

    /// <summary>A step answer with the given status (completed by default).</summary>
    public static ProcessResult Answer(string stepName, StepExecutionStatus status = StepExecutionStatus.Completed, string? targetProcessorName = null) =>
        new()
        {
            ProcessId = Guid.NewGuid(),
            ServiceVersion = "1",
            State = status == StepExecutionStatus.Completed ? ProcessExecutionState.Complete : ProcessExecutionState.Active,
            TargetProcessorName = targetProcessorName,
            Steps = [new ProcessStepResult
            {
                StepName = stepName,
                CandidateStatus = StepCandidateStatus.Built,
                IncludedInExecutionPlan = true,
                ExecutionStatus = status
            }]
        };

    IKaleidoQueryableClient IKaleidoQueryableClientFactory.GetClient(string name) => new QueryableClient(this, name);

    IKaleidoQueryableClient IKaleidoQueryableClientFactory.GetClient(string name, string version) => new QueryableClient(this, name, version);

    IKaleidoProcessorClient IKaleidoProcessorClientFactory.GetClient(string name) => new ProcessorClient(this, name);

    IKaleidoProcessorClient IKaleidoProcessorClientFactory.GetClient(string name, string version) => new ProcessorClient(this, name, version);

    private static string Key(string client, string name, string? view) => $"{client}|{name}|{view}";

    private QueryResult<T> Query<T>(string client, string source, string? view, object? request, string? version)
        where T : class
    {
        SentQueries.Add((client, source, request, version));

        if (!_queries.TryGetValue(Key(client, source, view), out var results))
        {
            throw new InvalidOperationException($"No answer registered for {client}/{source}/{view}.");
        }

        var rows = results(request).Cast<T>().ToArray();
        return new QueryResult<T>(rows.Length, 0, rows.Length, rows);
    }

    private ProcessResult Execute(string client, object step, string? version, Guid? processId)
    {
        SentSteps.Add((client, step, version, processId));

        return _steps.TryGetValue(Key(client, step.GetType().Name, null), out var response)
            ? response(step)
            : throw new InvalidOperationException($"No answer registered for {client}/{step.GetType().Name}.");
    }

    private sealed class QueryableClient(FakeKaleido fake, string name, string? version = null) : IKaleidoQueryableClient
    {
        public Task<QueryResult<TView>> QueryViewAsync<TParameters, TView>(string source, string view, QueryRequest<TParameters> request, CancellationToken cancellationToken)
            where TParameters : class
            where TView : class =>
            Task.FromResult(fake.Query<TView>(name, source, view, request.ViewParameters, version));

        public Task<QueryResult<TResult>> QuerySourceAsync<TResult>(string source, QueryRequest request, CancellationToken cancellationToken)
            where TResult : class =>
            Task.FromResult(fake.Query<TResult>(name, source, null, request, version));

        public Task<QueryResult<TResult>> QuerySourceAsync<TParameters, TResult>(string source, QueryRequest<TParameters> request, CancellationToken cancellationToken)
            where TParameters : class
            where TResult : class =>
            Task.FromResult(fake.Query<TResult>(name, source, null, request.ViewParameters, version));
    }

    private sealed class ProcessorClient(FakeKaleido fake, string name, string? version = null) : IKaleidoProcessorClient
    {
        public Task<ProcessStateSnapshot?> GetProcessStateAsync(Guid processId, CancellationToken cancellationToken) =>
            Task.FromResult<ProcessStateSnapshot?>(null);

        public Task<ProcessResult> ExecuteAsync(ProcessRequest request, string? idempotencyKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ProcessResult> ExecuteStepAsync<TStep>(TStep processStep, Guid? processId, string? idempotencyKey, CancellationToken cancellationToken)
            where TStep : class =>
            Task.FromResult(fake.Execute(name, processStep, version, processId));

        public Task<ProcessResult> ExecuteStepAsync(string stepName, object processStep, Guid? processId, string? idempotencyKey, CancellationToken cancellationToken) =>
            Task.FromResult(fake.Execute(name, processStep, version, processId));
    }
}
