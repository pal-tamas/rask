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

    // A POST ends when its frames are taken, often before the call it brought: a fault's log line then asked the ended
    // request for its services, and the call was never answered.
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_call_is_the_channels_work_and_none_of_the_request_that_brought_it(LiveTransportKind transport)
    {
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var host = DataTestConnection.Host(new DataProbe(), postsLastUntil: answered.Task);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        var sent = page.SendAsync(Query(1, "InARequest"));
        var reply = await page.ReplyAsync();
        answered.SetResult();
        await sent;

        Assert.False(reply.GetProperty("ok").GetBoolean());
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
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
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
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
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
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        await page.DropAsync();
        await probe.Cancelled.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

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
    public async Task A_read_is_answered_while_a_slower_read_still_runs(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Query(1, "Held"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        await page.SendAsync(Query(2, "Echo", new { n = 2 }));
        var first = await page.ReplyAsync();
        probe.Release.SetResult();
        var held = await page.ReplyAsync();

        Assert.Equal(2, IdOf(first));
        Assert.Equal(1, IdOf(held));
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_read_waits_for_the_writes_sent_before_it_so_it_sees_what_they_saved(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Call(1, "Gate", key: "save"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        await page.SendAsync(Query(2, "Saved"));
        await page.TakenSoFarAsync();
        var early = await page.TryNextAsync(TimeSpan.FromMilliseconds(300));
        probe.Release.SetResult();
        var replies = new[] { await page.ReplyAsync(), await page.ReplyAsync() };

        Assert.Null(early);
        Assert.Equal([1L, 2L], replies.Select(IdOf).ToArray());
        Assert.Equal(1, replies[1].GetProperty("ok").GetInt32());
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_read_sent_before_a_write_does_not_wait_for_it(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Query(1, "Held"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        await page.SendAsync(Call(2, "Count", key: "after"));
        var write = await page.ReplyAsync();
        probe.Release.SetResult();
        var read = await page.ReplyAsync();

        Assert.Equal(2, IdOf(write));
        Assert.Equal(1, IdOf(read));
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_write_with_no_key_is_refused_at_once_as_malformed_and_never_runs(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Call(1, "Count"));
        var missing = await page.ReplyAsync();
        await page.SendAsync(new { type = "call", id = 2, op = "Count", key = "" });
        var empty = await page.ReplyAsync();
        await page.SendAsync(new { type = "call", id = 3, op = "Count", key = 42 });
        var notText = await page.ReplyAsync();

        Assert.Equal([1L, 2L, 3L], new[] { missing, empty, notText }.Select(IdOf).ToArray());
        Assert.All([missing, empty, notText], reply =>
        {
            var refused = reply.GetProperty("refused");
            Assert.Equal("malformed", refused.GetProperty("kind").GetString());
            Assert.False(string.IsNullOrWhiteSpace(refused.GetProperty("sentence").GetString()));
        });
        Assert.Equal(0, probe.Counted);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task The_same_write_sent_again_with_its_key_runs_after_a_keyless_refusal(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Call(1, "Count"));
        _ = await page.ReplyAsync();

        await page.SendAsync(Call(2, "Count", key: "now-keyed"));
        var reply = await page.ReplyAsync();

        Assert.Equal(1, reply.GetProperty("ok").GetInt32());
        Assert.Equal(1, probe.Counted);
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
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        await page.SendAsync(new { type = "cancel", id = 1 });
        await probe.Cancelled.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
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
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
        await page.SendAsync(Call(2, "Count", key: "waits"));

        await page.SendAsync(new { type = "cancel", id = 2 });
        // Released only once the server has taken the cancel: released before, the gate's end could start the
        // waiting write first, and a write that has begun runs to its end.
        await page.TakenSoFarAsync();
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
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        await page.SendAsync(Query(2, "Echo"));
        var reason = await page.ClosedAsync();

        await using var back = await DataTestConnection.ReadyAsync(host, transport, session: page.Session);
        probe.Release.SetResult();
        var held = await back.ReplyAsync();

        Assert.Equal("handler backlog", reason);
        Assert.Equal(page.Session, back.Session);
        // The call the ended connection made still ran, and is answered on the page's next one.
        Assert.Equal(1, IdOf(held));
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Calls_whose_bytes_pass_MaxPendingHandlerBytes_end_the_connection(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe, o => o.MaxPendingHandlerBytes = 400);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Query(1, "Held"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        await page.SendAsync(Query(2, "Echo", new { text = new string('x', 500) }));
        var reason = await page.ClosedAsync();
        // The held call answered on the page's next connection before the host goes: no answer is left racing it.
        await using var back = await DataTestConnection.ReadyAsync(host, transport, session: page.Session);
        probe.Release.SetResult();
        var held = await back.ReplyAsync();

        Assert.Equal("handler backlog", reason);
        Assert.Equal(1, IdOf(held));
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_call_within_MaxPendingHandlerBytes_runs(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe(), o => o.MaxPendingHandlerBytes = 4000);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Query(1, "Echo", new { text = new string('x', 500) }));
        var reply = await page.ReplyAsync();

        Assert.Equal(500, reply.GetProperty("ok").GetProperty("text").GetString()!.Length);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_call_that_runs_past_HandlerTimeout_is_cancelled_and_answered_with_a_fault(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe, o => o.HandlerTimeout = TimeSpan.FromMilliseconds(200));
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        await page.SendAsync(Query(1, "Held"));
        var reply = await page.ReplyAsync();

        Assert.True(probe.Cancelled.Task.IsCompleted);
        Assert.False(string.IsNullOrEmpty(reply.GetProperty("fault").GetProperty("reference").GetString()));
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task More_frames_a_second_than_MaxInboundFramesPerSecond_end_the_connection(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe(), o => o.MaxInboundFramesPerSecond = 3);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);

        if (transport == LiveTransportKind.Http)
        {
            var batch = JsonSerializer.Serialize(Enumerable.Range(1, 5).Select(i => Query(i, "Echo")).ToArray());
            Assert.Equal(HttpStatusCode.TooManyRequests, await page.PostAsync(batch));
        }
        else
        {
            // The server ends the connection as soon as it has read one too many, which may be before the last is sent.
            for (var i = 1; i <= 8 && await page.TrySendAsync(Query(i, "Echo")); i++)
            {
                // Sent; the next one follows at once.
            }
        }

        Assert.Equal("frame rate", await page.ClosedAsync());
    }

    [Fact]
    public async Task A_post_carries_several_frames_and_they_are_taken_in_order()
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, LiveTransportKind.Http);
        var batch = JsonSerializer.Serialize(new[] { Call(1, "Slow", key: "a"), Call(2, "Fast", key: "b"), Query(3, "Trail") });

        var status = await page.PostAsync(batch);
        var replies = new[] { await page.ReplyAsync(), await page.ReplyAsync(), await page.ReplyAsync() };

        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal([1L, 2L, 3L], replies.Select(IdOf).ToArray());
        Assert.Equal(["slow", "fast"], replies[2].GetProperty("ok").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    [Theory]
    [InlineData("[]", HttpStatusCode.NoContent)]
    [InlineData("{}", HttpStatusCode.BadRequest)]
    [InlineData("[1, \"two\", null]", HttpStatusCode.NoContent)]
    [InlineData("not json", HttpStatusCode.BadRequest)]
    public async Task A_post_that_carries_no_call_runs_nothing(string body, HttpStatusCode expected)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, LiveTransportKind.Http);

        var status = await page.PostAsync(body);

        Assert.Equal(expected, status);
        Assert.Equal(0, probe.Counted);
    }

    // ── Capacity (a data channel counts as a live session) ──────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_channel_past_MaxSessions_is_refused_for_capacity(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        host.Store.MaxSessions = 1;
        await using var first = await DataTestConnection.ReadyAsync(host, transport);

        await using var second = await DataTestConnection.OpenAsync(host, transport);
        var answer = await second.HelloAnswerAsync();

        Assert.Null(answer);
        Assert.Equal("capacity", await second.ClosedAsync());
        Assert.Equal(1, host.Services.GetRequiredService<DataChannel>().Count);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Coming_back_to_ones_own_channel_takes_no_new_slot(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        host.Store.MaxSessions = 1;
        await using var first = await DataTestConnection.ReadyAsync(host, transport);
        await first.DropAsync();

        await using var back = await DataTestConnection.ReadyAsync(host, transport, session: first.Session);

        Assert.Equal(first.Session, back.Session);
        Assert.Equal(1, host.Store.LiveCount);
    }

    [Fact]
    public async Task A_data_channel_holds_a_slot_a_page_would_have_taken()
    {
        using var host = DataTestConnection.Host(new DataProbe());
        host.Store.MaxSessions = 1;
        await using var channel = await DataTestConnection.ReadyAsync(host, LiveTransportKind.WebSocket);

        using var page = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, page.StatusCode);
        Assert.Equal(1, host.Store.LiveCount);
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_channel_that_expired_hands_its_slot_back(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe(), o => o.SessionGracePeriod = TimeSpan.FromMilliseconds(100));
        host.Store.MaxSessions = 1;
        await using var first = await DataTestConnection.ReadyAsync(host, transport);

        await first.DropAsync();
        await Rask.TestSupport.WaitFor.True(() => host.Store.LiveCount == 0, "the expired channel hands its slot back");

        await using var next = await DataTestConnection.ReadyAsync(host, transport);
        Assert.NotEqual(first.Session, next.Session);
    }

    // ── Drain ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_stopping_host_lets_a_running_write_finish_then_ends_the_connection_as_going_away(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe, o => o.ShutdownDrainTimeout = TimeSpan.FromSeconds(10));
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        await page.SendAsync(Call(1, "Gate", key: "mid-save"));
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        var stopping = host.StopAsync();
        await Task.Delay(100, TestContext.Current.CancellationToken);
        probe.Release.SetResult();
        var reply = await page.ReplyAsync();
        var reason = await page.ClosedAsync();
        await stopping.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        Assert.Equal(1, reply.GetProperty("ok").GetInt32());
        Assert.Equal("server-shutdown", reason);
        Assert.Equal(0, host.Services.GetRequiredService<DataChannel>().Count);
        Assert.Equal(0, host.Store.LiveCount);
    }

    // ── The generated code's entry point ──────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_call_registered_through_the_generated_codes_entry_point_runs_with_its_args_and_user(LiveTransportKind transport)
    {
        using var host = DataTestConnection.Host(new DataProbe());
        await using var page = await DataTestConnection.ReadyAsync(host, transport, user: "ann");

        await page.SendAsync(Query(1, "Generated", new { n = 7 }));
        var reply = await page.ReplyAsync();

        var ok = reply.GetProperty("ok");
        Assert.Equal(7, ok.GetProperty("n").GetInt32());
        Assert.Equal("ann", ok.GetProperty("user").GetString());
        Assert.True(ok.GetProperty("scoped").GetBoolean());
    }
}
