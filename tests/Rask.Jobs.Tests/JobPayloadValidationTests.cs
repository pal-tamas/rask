using Microsoft.Extensions.DependencyInjection;

namespace Rask.Jobs.Tests;

/// <summary>A job whose payload has rules: a positive quantity, a named label.</summary>
public sealed record PrintLabels(string Label, int Quantity) : IJob;

public sealed class PrintLabelsHandler(Recorder recorder) : IJobHandler<PrintLabels>
{
    public Task Handle(PrintLabels job)
    {
        recorder.Add($"{job.Label}x{job.Quantity}");
        return Task.CompletedTask;
    }
}

/// <summary>A job that answers, with a rule on its payload.</summary>
public sealed record CountLabels(int Quantity) : IJob<int>;

public sealed class CountLabelsHandler : IJobHandler<CountLabels, int>
{
    public Task<int> Handle(CountLabels job) => Task.FromResult(job.Quantity);
}

/// <summary>
///     The payload check the Rask host registers (its DataAnnotations and AbstractValidator pass), stood in for here by
///     the rules of the two jobs above. It records the scope it was asked in.
/// </summary>
internal sealed class LabelRules : IPayloadValidator
{
    public List<IServiceProvider> AskedIn { get; } = [];

    public ValueTask<IReadOnlyList<RequestValidationError>> Validate(object payload, IServiceProvider services)
    {
        AskedIn.Add(services);
        IReadOnlyList<RequestValidationError> errors = payload switch
        {
            PrintLabels print => Print(print),
            CountLabels { Quantity: <= 0 } => [new RequestValidationError(nameof(CountLabels.Quantity), "Count at least one label.")],
            _ => [],
        };
        return ValueTask.FromResult(errors);
    }

    private static List<RequestValidationError> Print(PrintLabels request)
    {
        var errors = new List<RequestValidationError>();
        if (request.Quantity <= 0)
        {
            errors.Add(new RequestValidationError(nameof(PrintLabels.Quantity), "Print at least one label."));
        }

        if (request.Label.Length == 0)
        {
            errors.Add(new RequestValidationError(nameof(PrintLabels.Label), "Name the label."));
        }

        return errors;
    }
}

/// <summary>
///     A job's payload is checked when it is enqueued or run (owner decision Q8), with the rules the app wrote for it: an
///     invalid job throws <see cref="UnprocessableContent" /> at the call, field by field, and no row is written.
/// </summary>
public sealed class JobPayloadValidationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static JobsHarness Harness(LabelRules? rules = null) =>
        new(services: s => s.AddSingleton<IPayloadValidator>(rules ?? new LabelRules()));

    [Fact]
    public async Task A_valid_job_is_written()
    {
        await using var h = Harness();

        await h.Queue.Enqueue(new PrintLabels("box", 3), Ct);

        Assert.Equal(1, await h.CountJobsAsync());
    }

    [Fact]
    public async Task An_invalid_job_is_refused_at_the_call_field_by_field_and_nothing_is_written()
    {
        await using var h = Harness();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => h.Queue.Enqueue(new PrintLabels("", 0), Ct).AsTask());

        Assert.Equal(["Print at least one label."], refused.Errors["Quantity"]);
        Assert.Equal(["Name the label."], refused.Errors["Label"]);
        Assert.Equal(0, await h.CountJobsAsync());
    }

    [Fact]
    public async Task An_invalid_job_enqueued_unless_waiting_is_refused_too()
    {
        await using var h = Harness();

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => h.Queue.Enqueue(new PrintLabels("box", 0), Ct).UnlessWaiting().AsTask());

        Assert.Equal(0, await h.CountJobsAsync());
    }

    [Fact]
    public async Task One_invalid_job_refuses_its_whole_batch()
    {
        await using var h = Harness();
        await using var scope = h.Get<IServiceScopeFactory>().CreateAsyncScope();
        using var work = Ambient.Enter(scope.ServiceProvider);

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            Jobs.Enqueue([new PrintLabels("a", 1), new PrintLabels("b", 0), new PrintLabels("c", 2)], Ct).AsTask());

        Assert.Equal(0, await h.CountJobsAsync());
    }

    [Fact]
    public async Task An_invalid_job_run_and_awaited_is_refused_before_it_is_written()
    {
        await using var h = Harness();

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => h.Queue.Run(new CountLabels(0), Ct).AsTask());

        Assert.Equal(0, await h.CountJobsAsync());
    }

    [Fact]
    public async Task The_check_is_asked_in_the_scope_of_the_work_that_enqueues()
    {
        var rules = new LabelRules();
        await using var h = Harness(rules);
        await using var scope = h.Get<IServiceScopeFactory>().CreateAsyncScope();
        using var work = Ambient.Enter(scope.ServiceProvider);

        await Jobs.Enqueue(new PrintLabels("box", 1), Ct);

        Assert.Same(scope.ServiceProvider, Assert.Single(rules.AskedIn));
    }

    [Fact]
    public async Task A_job_nothing_validates_is_written_as_it_is()
    {
        await using var h = new JobsHarness();

        await h.Queue.Enqueue(new PrintLabels("", 0), Ct);

        Assert.Equal(1, await h.CountJobsAsync());
    }

    [Fact]
    public async Task The_fake_refuses_an_invalid_job_as_the_queue_does_and_records_nothing()
    {
        await using var services = new ServiceCollection()
            .AddSingleton(new Recorder())
            .AddSingleton<IPayloadValidator, LabelRules>()
            .BuildServiceProvider();
        using var ambient = Ambient.Enter(services);
        using var jobs = Jobs.Fake();

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Jobs.Enqueue(new PrintLabels("box", 0), Ct).AsTask());

        jobs.Enqueued<PrintLabels>().None();
    }

    [Fact]
    public async Task The_fake_records_a_valid_job_and_runs_it_through_its_handler()
    {
        await using var services = new ServiceCollection()
            .AddSingleton(new Recorder())
            .AddSingleton<IPayloadValidator, LabelRules>()
            .BuildServiceProvider();
        using var ambient = Ambient.Enter(services);
        using var jobs = Jobs.Fake();
        await Jobs.Enqueue(new PrintLabels("box", 2), Ct);

        await jobs.Run(Ct);

        Assert.Equal(["boxx2"], services.GetRequiredService<Recorder>().Values);
    }
}
