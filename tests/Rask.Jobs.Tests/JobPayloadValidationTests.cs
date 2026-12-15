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

/// <summary>The validator an app registers for its requests, which a job's payload goes through too.</summary>
public sealed class LabelRules : IRequestValidator<PrintLabels>, IRequestValidator<CountLabels>
{
    public ValueTask<IReadOnlyList<RequestValidationError>> Validate(PrintLabels request)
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

        return ValueTask.FromResult<IReadOnlyList<RequestValidationError>>(errors);
    }

    public ValueTask<IReadOnlyList<RequestValidationError>> Validate(CountLabels request) =>
        ValueTask.FromResult<IReadOnlyList<RequestValidationError>>(
            request.Quantity > 0 ? [] : [new RequestValidationError(nameof(CountLabels.Quantity), "Count at least one label.")]);
}

/// <summary>
///     A job's payload is checked when it is enqueued or run (owner decision Q8), with the validators the app registered for
///     its requests: an invalid job throws <see cref="UnprocessableContent" /> at the call, field by field, and no row is written.
/// </summary>
public sealed class JobPayloadValidationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static JobsHarness Harness() =>
        new(services: s => s.AddSingleton<IRequestValidator<PrintLabels>, LabelRules>().AddSingleton<IRequestValidator<CountLabels>, LabelRules>());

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
            .AddSingleton<IRequestValidator<PrintLabels>, LabelRules>()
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
            .AddSingleton<IRequestValidator<PrintLabels>, LabelRules>()
            .BuildServiceProvider();
        using var ambient = Ambient.Enter(services);
        using var jobs = Jobs.Fake();
        await Jobs.Enqueue(new PrintLabels("box", 2), Ct);

        await jobs.Run(Ct);

        Assert.Equal(["boxx2"], services.GetRequiredService<Recorder>().Values);
    }
}
