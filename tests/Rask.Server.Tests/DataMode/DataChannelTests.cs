using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rask.Server.DataMode;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.DataMode;

/// <summary>
///     The data channel over the live endpoints — a WebSocket whose hello says <c>mode:"data"</c>, and the SSE+POST
///     fallback marked <c>Rask-Mode: data</c> — each contract asserted once and held by both transports.
/// </summary>
public sealed class DataChannelTests
{
    public static TheoryData<LiveTransportKind> Transports() => LiveTestConnection.Transports();

    private static object Call(long id, string op, object? args = null, string? key = null) =>
        key is null ? new { type = "call", id, op, args } : new { type = "call", id, op, args, key };

    private static object Query(long id, string op, object? args = null) => new { type = "query", id, op, args };

    private static long IdOf(JsonElement frame) => frame.GetProperty("id").GetInt64();

    // ── The own-page proof (W7) ────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task The_apps_own_page_is_answered_ready_with_its_channel_and_the_contract(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());

        await using var page = await DataTestConnection.OpenAsync(host, transport);
        var answer = await page.HelloAnswerAsync();

        Assert.Equal("ready", answer?.GetProperty("type").GetString());
        Assert.False(string.IsNullOrEmpty(page.Session));
        Assert.Equal(DataTestConnection.Contract(host), answer?.GetProperty("contract").GetString());
    }

    [Theory]
    [InlineData(DataCaller.Curl)]
    [InlineData(DataCaller.WrongEcho)]
    [InlineData(DataCaller.NoOrigin)]
    public async Task A_socket_that_is_not_the_apps_own_page_is_closed_without_a_channel(DataCaller caller)
    {
        using var host = DataTestConnection.Host(new DataProbe());

        await using var page = await DataTestConnection.OpenAsync(host, LiveTransportKind.WebSocket, caller);
        var reason = await page.ClosedAsync();

        Assert.Equal("proof", reason);
        Assert.Equal(0, host.Services.GetRequiredService<DataChannel>().Count);
    }

    [Theory]
    [InlineData(DataCaller.Curl)]
    [InlineData(DataCaller.WrongEcho)]
    [InlineData(DataCaller.NoOrigin)]
    public async Task A_stream_that_is_not_the_apps_own_page_is_answered_404(DataCaller caller)
    {
        using var host = DataTestConnection.Host(new DataProbe());

        await using var page = await DataTestConnection.OpenAsync(host, LiveTransportKind.Http, caller);

        Assert.Equal(HttpStatusCode.NotFound, page.Status);
        Assert.Equal(0, host.Services.GetRequiredService<DataChannel>().Count);
    }

    [Fact]
    public async Task A_socket_from_another_origin_is_refused_at_the_upgrade()
    {
        using var host = DataTestConnection.Host(new DataProbe());

        var opening = DataTestConnection.OpenAsync(host, LiveTransportKind.WebSocket, DataCaller.ForeignOrigin);

        await Assert.ThrowsAnyAsync<Exception>(() => opening);
    }

    [Fact]
    public async Task A_stream_from_another_origin_is_answered_403()
    {
        using var host = DataTestConnection.Host(new DataProbe());

        await using var page = await DataTestConnection.OpenAsync(host, LiveTransportKind.Http, DataCaller.ForeignOrigin);

        Assert.Equal(HttpStatusCode.Forbidden, page.Status);
    }

    [Theory]
    [InlineData(DataCaller.Curl, HttpStatusCode.NotFound)]
    [InlineData(DataCaller.WrongEcho, HttpStatusCode.NotFound)]
    [InlineData(DataCaller.NoOrigin, HttpStatusCode.NotFound)]
    [InlineData(DataCaller.ForeignOrigin, HttpStatusCode.Forbidden)]
    public async Task A_post_that_is_not_the_apps_own_page_runs_nothing(DataCaller caller, HttpStatusCode expected)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, LiveTransportKind.Http);

        var status = await page.PostAsync(JsonSerializer.Serialize(new[] { Call(1, "Count", key: "k") }), caller: caller);

        Assert.Equal(expected, status);
        Assert.Equal(0, probe.Counted);
    }

    [Fact]
    public async Task A_post_naming_no_channel_or_an_old_stream_runs_nothing()
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, LiveTransportKind.Http);
        var body = JsonSerializer.Serialize(new[] { Call(1, "Count", key: "k") });

        var unknown = await page.PostAsync(body, session: "no-such-channel");
        var stale = await page.PostAsync(body, generation: "0");

        Assert.Equal(HttpStatusCode.NotFound, unknown);
        Assert.Equal(HttpStatusCode.Conflict, stale);
        Assert.Equal(0, probe.Counted);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Another_user_cannot_come_back_to_a_users_channel(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var ann = await DataTestConnection.ReadyAsync(host, transport, user: "ann");

        await using var bob = await DataTestConnection.ReadyAsync(host, transport, session: ann.Session, user: "bob");

        Assert.NotEqual(ann.Session, bob.Session);
        Assert.Equal(2, host.Services.GetRequiredService<DataChannel>().Count);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_call_runs_as_the_user_who_opened_the_channel(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport, user: "ann");

        await page.SendAsync(Query(1, "Who"));
        var reply = await page.ReplyAsync();

        Assert.Equal(1, IdOf(reply));
        Assert.Equal("ann", Assert.Single(probe.Users));
    }

    // ── Contract and unknown ops ───────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_page_built_against_another_contract_is_told_to_rebuild_and_gets_no_channel(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());

        await using var page = await DataTestConnection.OpenAsync(host, transport, contract: "built-before-the-deploy");
        var answer = await page.HelloAnswerAsync();

        Assert.Equal("rebuild", answer?.GetProperty("type").GetString());
        Assert.Equal(DataTestConnection.Contract(host), answer?.GetProperty("contract").GetString());
        Assert.Equal("rebuild", await page.ClosedAsync());
        Assert.Equal(0, host.Services.GetRequiredService<DataChannel>().Count);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task An_op_this_server_does_not_have_is_answered_unknown(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Call(7, "Gone.Site:5b2e", key: "k"));
        var reply = await page.ReplyAsync();

        Assert.Equal(7, IdOf(reply));
        Assert.True(reply.GetProperty("unknown").GetBoolean());
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_write_sent_as_a_query_is_answered_unknown_and_does_not_run(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Query(3, "Count"));
        var reply = await page.ReplyAsync();

        Assert.True(reply.GetProperty("unknown").GetBoolean());
        Assert.Equal(0, probe.Counted);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Frames_that_are_not_calls_are_passed_over_and_the_channel_goes_on(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(new { type = "call", op = "Echo" });
        await page.SendAsync(new { type = "call", id = 0, op = "Echo" });
        await page.SendAsync(new { type = "call", id = "1", op = "Echo" });
        await page.SendAsync(new { type = "teleport", id = 2 });
        await page.SendAsync(new { type = "cancel", id = 99 });
        await page.SendAsync(Query(4, "Echo", new { n = 4 }));
        var reply = await page.ReplyAsync();

        Assert.Equal(4, IdOf(reply));
        Assert.Equal(4, reply.GetProperty("ok").GetProperty("n").GetInt32());
    }

    // ── Answers ────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_refusal_is_answered_with_its_sentence_and_a_fault_with_a_reference(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Call(1, "Refuses", key: "r"));
        var refused = await page.ReplyAsync();
        await page.SendAsync(Query(2, "Throws"));
        var fault = await page.ReplyAsync();

        Assert.Equal("That name is taken.", refused.GetProperty("refused").GetProperty("sentence").GetString());
        Assert.False(string.IsNullOrEmpty(fault.GetProperty("fault").GetProperty("reference").GetString()));
        Assert.DoesNotContain("broken", fault.ToString(), StringComparison.Ordinal);
    }

    // ── Resend after a drop ────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_write_still_running_when_the_connection_dropped_runs_once_and_answers_on_the_next(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var first = await DataTestConnection.ReadyAsync(host, transport);
        await first.SendAsync(Call(1, "Gate", key: "g"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling);
        await first.DropAsync();

        await using var second = await DataTestConnection.ReadyAsync(host, transport, session: first.Session);
        await second.SendAsync(Call(1, "Gate", key: "g"));
        probe.Release.SetResult();
        var reply = await second.ReplyAsync();

        Assert.Equal(first.Session, second.Session);
        Assert.Equal(1, IdOf(reply));
        Assert.Equal(1, reply.GetProperty("ok").GetInt32());
        Assert.Equal(1, probe.Counted);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_write_answered_while_the_page_was_away_answers_the_same_when_sent_again(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var first = await DataTestConnection.ReadyAsync(host, transport);
        await first.SendAsync(Call(1, "Gate", key: "g"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling);
        await first.DropAsync();
        probe.Release.SetResult();
        await Rask.TestSupport.WaitFor.True(() => host.Services.GetRequiredService<DataChannel>().Count == 1 && probe.Counted == 1, "the write finishes");

        await using var second = await DataTestConnection.ReadyAsync(host, transport, session: first.Session);
        await second.SendAsync(Call(1, "Gate", key: "g"));
        var reply = await second.ReplyAsync();

        Assert.Equal(1, reply.GetProperty("ok").GetInt32());
        Assert.Equal(1, probe.Counted);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_read_sent_again_after_a_drop_runs_again(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var first = await DataTestConnection.ReadyAsync(host, transport);
        await first.DropAsync();

        await using var second = await DataTestConnection.ReadyAsync(host, transport, session: first.Session);
        await second.SendAsync(Query(5, "Echo", new { again = true }));
        var reply = await second.ReplyAsync();

        Assert.True(reply.GetProperty("ok").GetProperty("again").GetBoolean());
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_channel_whose_page_never_came_back_goes_after_the_grace_period_and_its_reads_are_cancelled(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe, o => o.SessionGracePeriod = TimeSpan.FromMilliseconds(100));
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Query(1, "Held"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling);

        await page.DropAsync();
        await probe.Cancelled.Task.WaitAsync(LiveFrames.HangCeiling);

        await Rask.TestSupport.WaitFor.True(() => host.Services.GetRequiredService<DataChannel>().Count == 0, "the channel goes");
        await using var later = await DataTestConnection.ReadyAsync(host, transport, session: page.Session);
        Assert.NotEqual(page.Session, later.Session);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_newer_connection_takes_the_channel_over_from_the_older_one(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var older = await DataTestConnection.ReadyAsync(host, transport);

        await using var newer = await DataTestConnection.ReadyAsync(host, transport, session: older.Session);
        await newer.SendAsync(Query(1, "Echo", new { n = 1 }));
        var reply = await newer.ReplyAsync();

        Assert.Equal(1, IdOf(reply));
        Assert.Null(await older.TryNextAsync(TimeSpan.FromMilliseconds(200)));
    }

    // ── Idempotent replay ──────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_write_sent_again_with_its_key_answers_what_it_answered_and_does_not_run_again(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Call(1, "Count", key: "same"));
        var first = await page.ReplyAsync();
        await page.SendAsync(Call(2, "Count", key: "same"));
        var replayed = await page.ReplyAsync();
        await page.SendAsync(Call(3, "Count", key: "other"));
        var fresh = await page.ReplyAsync();

        Assert.Equal(1, first.GetProperty("ok").GetInt32());
        Assert.Equal((2L, 1), (IdOf(replayed), replayed.GetProperty("ok").GetInt32()));
        Assert.Equal(2, fresh.GetProperty("ok").GetInt32());
        Assert.Equal(2, probe.Counted);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_key_is_remembered_across_channels_for_its_own_user_only(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var ann = await DataTestConnection.ReadyAsync(host, transport, user: "ann");
        await ann.SendAsync(Call(1, "Count", key: "shared"));
        await ann.ReplyAsync();

        await using var annAgain = await DataTestConnection.ReadyAsync(host, transport, user: "ann");
        await annAgain.SendAsync(Call(1, "Count", key: "shared"));
        var replayed = await annAgain.ReplyAsync();
        await using var bob = await DataTestConnection.ReadyAsync(host, transport, user: "bob");
        await bob.SendAsync(Call(1, "Count", key: "shared"));
        var bobs = await bob.ReplyAsync();

        Assert.Equal(1, replayed.GetProperty("ok").GetInt32());
        Assert.Equal(2, bobs.GetProperty("ok").GetInt32());
        Assert.Equal(2, probe.Counted);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_refused_write_sent_again_is_refused_again_without_running(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Call(1, "Refuses", key: "no"));
        var first = await page.ReplyAsync();
        await page.SendAsync(Call(2, "Refuses", key: "no"));
        var again = await page.ReplyAsync();

        Assert.Equal(first.GetProperty("refused").ToString(), again.GetProperty("refused").ToString());
    }

    // ── Order ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Writes_run_and_answer_in_the_order_they_were_sent(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Call(1, "Slow", key: "a"));
        await page.SendAsync(Call(2, "Fast", key: "b"));
        var firstReply = await page.ReplyAsync();
        var secondReply = await page.ReplyAsync();

        Assert.Equal(["slow", "fast"], probe.Trail.ToArray());
        Assert.Equal([1L, 2L], new[] { IdOf(firstReply), IdOf(secondReply) });
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_read_is_answered_while_a_slower_read_and_a_slower_write_still_run(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Query(1, "Held"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling);
        await page.SendAsync(Call(2, "Gate", key: "g"));

        await page.SendAsync(Query(3, "Echo", new { n = 3 }));
        var first = await page.ReplyAsync();
        probe.Release.SetResult();
        var rest = new[] { await page.ReplyAsync(), await page.ReplyAsync() };

        Assert.Equal(3, IdOf(first));
        Assert.Equal([1L, 2L], rest.Select(IdOf).Order().ToArray());
    }

    // ── Cancel ─────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_cancelled_read_stops_and_is_never_answered(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Query(1, "Held"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling);

        await page.SendAsync(new { type = "cancel", id = 1 });
        await probe.Cancelled.Task.WaitAsync(LiveFrames.HangCeiling);
        await page.SendAsync(Query(2, "Echo", new { n = 2 }));
        var next = await page.ReplyAsync();

        Assert.Equal(2, IdOf(next));
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_write_cancelled_while_it_waits_its_turn_never_runs_and_may_be_sent_again(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Call(1, "Gate", key: "first"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling);
        await page.SendAsync(Call(2, "Count", key: "waits"));

        await page.SendAsync(new { type = "cancel", id = 2 });
        probe.Release.SetResult();
        var gate = await page.ReplyAsync();
        await page.SendAsync(Call(3, "Count", key: "waits"));
        var sentAgain = await page.ReplyAsync();

        Assert.Equal(1, IdOf(gate));
        Assert.Equal(3, IdOf(sentAgain));
        Assert.Equal(2, sentAgain.GetProperty("ok").GetInt32());
        Assert.Equal(2, probe.Counted);
    }

    // ── Parts ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_reply_larger_than_the_pages_limit_comes_in_parts_that_make_the_whole_reply(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var page = await DataTestConnection.ReadyAsync(host, transport, limit: 256);

        await page.SendAsync(Query(9, "Big", new { size = 600 }));
        var parts = new List<JsonElement> { await page.NextAsync() };
        while (parts.Count < parts[0].GetProperty("of").GetInt32())
        {
            parts.Add(await page.NextAsync());
        }

        Assert.All(parts, p => Assert.Equal("part", p.GetProperty("type").GetString()));
        Assert.All(parts, p => Assert.True(p.GetProperty("data").GetString()!.Length <= 128));
        Assert.Equal(Enumerable.Range(0, parts.Count), parts.Select(p => p.GetProperty("seq").GetInt32()));
        using var whole = JsonDocument.Parse(string.Concat(parts.Select(p => p.GetProperty("data").GetString())));
        Assert.Equal(9, IdOf(whole.RootElement));
        Assert.Equal(new string('é', 600) + "😀", whole.RootElement.GetProperty("ok").GetString());
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_reply_within_the_limit_comes_whole(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var page = await DataTestConnection.ReadyAsync(host, transport, limit: 4096);

        await page.SendAsync(Query(1, "Big", new { size = 10 }));
        var frame = await page.NextAsync();

        Assert.Equal("reply", frame.GetProperty("type").GetString());
    }

    // ── Limits ─────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task More_calls_running_than_MaxPendingHandlers_ends_the_connection_and_the_channel_survives(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe, o => o.MaxPendingHandlers = 1);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Query(1, "Held"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling);

        await page.SendAsync(Query(2, "Echo"));
        var reason = await page.ClosedAsync();

        Assert.Equal("handler backlog", reason);
        probe.Release.SetResult();
        await using var back = await DataTestConnection.ReadyAsync(host, transport, session: page.Session);
        Assert.Equal(page.Session, back.Session);
    }
}
