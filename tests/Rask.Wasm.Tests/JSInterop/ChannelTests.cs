using System.Text.Json;

namespace Rask.Wasm.Tests.JsInteropRuntime;

/// <summary>
///     The data channel's client (<c>rask-channel.ts</c>) through a drop, a resend, a cancel, a reply in parts and
///     another contract — driven on Jint by <c>ChannelFixture.ts</c>. The server's half is
///     <c>Rask.Server.Tests.DataMode.DataChannelTests</c>.
/// </summary>
public sealed class ChannelTests
{
    private static readonly Lazy<JsonElement> Result = new(() => ScriptFixture.Run("ChannelFixture"));

    [Fact]
    public void The_hello_asks_for_data_mode_with_the_page_proof_and_the_contract()
    {
        var result = Result.Value.GetProperty("hello");

        var hello = result.GetProperty("hello");

        Assert.Equal("hello", hello.GetProperty("type").GetString());
        Assert.Equal("data", hello.GetProperty("mode").GetString());
        Assert.Equal("page-proof", hello.GetProperty("proof").GetString());
        Assert.Equal("c1", hello.GetProperty("contract").GetString());
        Assert.Equal(4096, hello.GetProperty("limit").GetInt32());
        Assert.False(hello.TryGetProperty("session", out _));
    }

    [Fact]
    public void The_stream_headers_say_the_same_as_the_hello()
    {
        var result = Result.Value.GetProperty("hello");

        var headers = result.GetProperty("headers");

        Assert.Equal("data", headers.GetProperty("Rask-Mode").GetString());
        Assert.Equal("page-proof", headers.GetProperty("rask-page").GetString());
        Assert.Equal("c1", headers.GetProperty("Rask-Contract").GetString());
        Assert.Equal("s1", headers.GetProperty("Rask-Session").GetString());
        Assert.Equal("4096", headers.GetProperty("Rask-Limit").GetString());
    }

    [Fact]
    public void A_call_made_before_the_server_is_ready_waits_and_leaves_once_with_its_key()
    {
        var result = Result.Value.GetProperty("hello");

        var afterReady = result.GetProperty("afterReady");

        Assert.Equal(1, result.GetProperty("sentBeforeReady").GetInt32());
        var call = Assert.Single(afterReady.EnumerateArray());
        Assert.Equal("call", call.GetProperty("type").GetString());
        Assert.Equal("Save", call.GetProperty("op").GetString());
        Assert.Equal("k1", call.GetProperty("key").GetString());
        Assert.Equal(result.GetProperty("id").GetInt32(), call.GetProperty("id").GetInt32());
        Assert.Equal("s1", result.GetProperty("session").GetString());
    }

    [Fact]
    public void After_a_drop_every_unanswered_call_goes_again_in_order_with_its_id_and_key()
    {
        var result = Result.Value.GetProperty("resend");

        var again = result.GetProperty("again").EnumerateArray().ToArray();

        Assert.Equal(["List", "Delete", "Rename"], again.Select(f => f.GetProperty("op").GetString()).ToArray());
        Assert.Equal(["query", "call", "call"], again.Select(f => f.GetProperty("type").GetString()).ToArray());
        Assert.False(again[0].TryGetProperty("key", out _));
        Assert.Equal("k2", again[1].GetProperty("key").GetString());
        Assert.Equal(result.GetProperty("ids")[0].GetInt32(), again[1].GetProperty("id").GetInt32());
        Assert.Equal(result.GetProperty("ids")[1].GetInt32(), again[2].GetProperty("id").GetInt32());
    }

    [Fact]
    public void The_next_hello_asks_for_the_same_channel_back()
    {
        var result = Result.Value.GetProperty("resend");

        var hello = result.GetProperty("hello");

        Assert.Equal("s1", hello.GetProperty("session").GetString());
    }

    [Fact]
    public void An_answer_settles_its_call_once_and_a_late_duplicate_is_passed_over()
    {
        var result = Result.Value.GetProperty("resend");

        var answers = result.GetProperty("answers");

        Assert.Equal("saved", answers.GetProperty("first").GetProperty("ok").GetString());
        Assert.Equal(2, answers.GetProperty("second").GetProperty("ok").GetArrayLength());
        Assert.Equal(2, result.GetProperty("waiting").GetInt32());
    }

    [Fact]
    public void Each_kind_of_answer_reaches_its_call()
    {
        var result = Result.Value.GetProperty("kinds");

        var answers = result.GetProperty("answers");

        Assert.Equal(JsonValueKind.Null, answers.GetProperty("ok").GetProperty("ok").ValueKind);
        Assert.Equal("Conflict", answers.GetProperty("refused").GetProperty("refused").GetProperty("kind").GetString());
        Assert.Equal("Taken.", answers.GetProperty("refused").GetProperty("refused").GetProperty("sentence").GetString());
        Assert.Equal("K7WQ2MZP", answers.GetProperty("fault").GetProperty("fault").GetProperty("reference").GetString());
        Assert.True(answers.GetProperty("unknown").GetProperty("unknown").GetBoolean());
        Assert.Equal(0, result.GetProperty("waiting").GetInt32());
    }

    [Fact]
    public void A_cancelled_call_is_told_once_answers_cancelled_and_is_never_sent_again()
    {
        var result = Result.Value.GetProperty("cancel");

        var sent = result.GetProperty("sent").EnumerateArray().ToArray();

        Assert.Equal(["query", "cancel"], sent.Select(f => f.GetProperty("type").GetString()).ToArray());
        Assert.Equal(sent[0].GetProperty("id").GetInt32(), sent[1].GetProperty("id").GetInt32());
        Assert.Empty(result.GetProperty("again").EnumerateArray());
        Assert.True(result.GetProperty("answers").GetProperty("read").GetProperty("cancelled").GetBoolean());
        Assert.Equal(0, result.GetProperty("waiting").GetInt32());
    }

    [Fact]
    public void A_reply_in_parts_out_of_order_and_repeated_is_one_reply()
    {
        var result = Result.Value.GetProperty("parts");

        var answers = result.GetProperty("answers");

        Assert.Equal(result.GetProperty("expected").GetString(), answers.GetProperty("big").GetProperty("ok").GetString());
        Assert.Equal(1, result.GetProperty("waitingBeforeLast").GetInt32());
    }

    [Fact]
    public void A_drop_mid_reply_drops_the_pieces_so_far_and_the_whole_reply_comes_again()
    {
        var result = Result.Value.GetProperty("parts");

        var answers = result.GetProperty("answers");

        Assert.Equal(1, result.GetProperty("tornAfterHalf").GetInt32());
        Assert.Equal("whole", answers.GetProperty("torn").GetProperty("ok").GetString());
        Assert.Equal(0, result.GetProperty("waiting").GetInt32());
    }

    [Fact]
    public void Another_contract_asks_the_page_to_rebuild_and_sends_nothing()
    {
        var result = Result.Value.GetProperty("rebuild");

        var rebuilt = result.GetProperty("rebuilt");

        Assert.Equal("c2", Assert.Single(rebuilt.EnumerateArray()).GetString());
        Assert.Equal(1, result.GetProperty("sent").GetInt32());
        Assert.Equal(1, result.GetProperty("waiting").GetInt32());
    }

    [Fact]
    public void The_pending_table_keeps_the_order_calls_were_made_and_settles_each_once()
    {
        var result = Result.Value.GetProperty("pending");

        var again = result.GetProperty("again").EnumerateArray().Select(e => e.GetString()).ToArray();

        Assert.Equal(["c3", "c2"], again);
        Assert.Equal(2, result.GetProperty("size").GetInt32());
        Assert.True(result.GetProperty("settledOnce").GetBoolean());
        Assert.False(result.GetProperty("settledTwice").GetBoolean());
        Assert.True(result.GetProperty("has2").GetBoolean());
        Assert.False(result.GetProperty("has1").GetBoolean());
    }
}
