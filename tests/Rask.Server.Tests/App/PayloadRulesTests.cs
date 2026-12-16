using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rask.Jobs;
using Rask.Tests.Shared;
using Rask.Values;

namespace Rask.Server.Tests.App;

// Inside Rask.* the bare word is the namespace; an app, outside it, writes `Jobs.Enqueue(job)` with no alias.
using Jobs = Rask.Jobs.Jobs;

/// <summary>A job whose payload has rules of its own: a positive count, and a label for a count over one.</summary>
public sealed record StencilCrates(string Label, int Count) : IJob, IRules
{
    public const string NoCount = "Stencil at least one crate.";

    public const string NoLabel = "Several crates need a label.";

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (Count < 1)
        {
            yield return Problem.At(Count, NoCount);
        }

        await Task.Yield();
        if (Count > 1 && Label.Length == 0)
        {
            yield return Problem.Whole(NoLabel);
        }
    }
}

public sealed class StencilCratesHandler : IJobHandler<StencilCrates>
{
    private static int _handled;

    public static int Handled => Volatile.Read(ref _handled);

    public Task Handle(StencilCrates job)
    {
        Interlocked.Increment(ref _handled);
        return Task.CompletedTask;
    }
}

/// <summary>A job's payload with no rules of its own: taken as it is.</summary>
public sealed record SweepDeck(string Deck) : IJob;

public sealed class SweepDeckHandler : IJobHandler<SweepDeck>
{
    public Task Handle(SweepDeck job) => Task.CompletedTask;
}

/// <summary>
///     The payload check the Rask host registers asks the payload's own <c>IRules.Rules()</c>: a job its rules refuse is
///     refused at <c>Jobs.Enqueue</c>, each problem under the member it names, and never handled.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed class PayloadRulesTests : IDisposable
{
    private readonly InMemorySqlite _database = new();

    public void Dispose() => _database.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_payload_check_tells_every_problem_of_the_payloads_rules_under_its_member()
    {
        var check = new PayloadValidator();

        var errors = await check.Validate(new StencilCrates("", 0), new ServiceCollection().BuildServiceProvider());

        Assert.Equal([(nameof(StencilCrates.Count), StencilCrates.NoCount)], errors.Select(static e => (e.Field, e.Message)));
    }

    [Fact]
    public async Task The_payload_check_tells_a_problem_about_the_whole_payload_under_the_empty_key()
    {
        var check = new PayloadValidator();

        var errors = await check.Validate(new StencilCrates("", 3), new ServiceCollection().BuildServiceProvider());

        Assert.Equal([(string.Empty, StencilCrates.NoLabel)], errors.Select(static e => (e.Field, e.Message)));
    }

    [Fact]
    public async Task The_payload_check_lets_a_payload_with_no_rules_through()
    {
        var check = new PayloadValidator();

        var errors = await check.Validate(new SweepDeck(""), new ServiceCollection().BuildServiceProvider());

        Assert.Empty(errors);
    }

    [Fact]
    public async Task A_job_its_rules_refuse_is_refused_at_the_enqueue_and_never_handled()
    {
        var app = await StartAsync();
        var before = StencilCratesHandler.Handled;

        try
        {
            var refused = await GetAsync(app, "/crates/enqueue?label=&count=0");
            var taken = await GetAsync(app, "/decks/enqueue?deck=");
            await Task.Delay(200, Ct);

            Assert.Equal("refused:Count", refused);
            Assert.Equal("enqueued", taken);
            Assert.IsType<PayloadValidator>(app.Services.GetRequiredService<IPayloadValidator>());
            Assert.Equal(before, StencilCratesHandler.Handled);
        }
        finally
        {
            await app.StopAsync(Ct);
        }
    }

    private async Task<WebApplication> StartAsync()
    {
        var app = RaskApp.Create([], builder =>
        {
            builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
            builder.Configuration.AddInMemoryCollection(
                [new KeyValuePair<string, string?>("Rask:ConnectionStrings:App", _database.ConnectionString)]);
        });

        app.MapEndpoints(endpoints =>
        {
            endpoints.MapGet("/crates/enqueue", async (string? label, int count) =>
            {
                try
                {
                    await Jobs.Enqueue(new StencilCrates(label ?? "", count));
                    return "enqueued";
                }
                catch (UnprocessableContent refused)
                {
                    return "refused:" + string.Join(',', refused.Errors.Keys);
                }
            });
            endpoints.MapGet("/decks/enqueue", async (string? deck) =>
            {
                await Jobs.Enqueue(new SweepDeck(deck ?? ""));
                return "enqueued";
            });
        });

        var built = app.Build<MinimalApp>();
        await using (var db = await built.Services.GetRequiredService<IDbContextFactory<RaskAppDbContext>>()
                         .CreateDbContextAsync(Ct))
        {
            await db.Database.EnsureCreatedAsync(Ct);
        }

        await built.StartAsync(Ct);
        return built;
    }

    private static async Task<string> GetAsync(WebApplication app, string path)
    {
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        return await client.GetStringAsync(path, Ct);
    }
}
