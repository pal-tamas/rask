using System.Text.Json;
using Rask.Wasm.DataMode;

namespace Rask.Wasm.Tests.DataMode;

/// <summary>
///     The data channel's client (<see cref="DataChannelClient" />) through what a real connection does to it: a hello, a
///     drop, a resend, a cancel, a reply in parts and another contract. The server's half is
///     <c>Rask.Server.Tests.DataMode.DataChannelTests</c>.
/// </summary>
public sealed class DataChannelClientTests
{
    private const string Ready = """{"type":"ready","session":"s1","contract":"c1"}""";

    [Fact]
    public void The_hello_asks_for_data_mode_with_the_page_proof_and_the_contract()
    {
        var wire = new Wire(limit: 4096);

        wire.Connect();

        using var hello = JsonDocument.Parse(wire.Sent[0]);
        var root = hello.RootElement;
        Assert.Equal("hello", root.GetProperty("type").GetString());
        Assert.Equal("data", root.GetProperty("mode").GetString());
        Assert.Equal("page-proof", root.GetProperty("proof").GetString());
        Assert.Equal("c1", root.GetProperty("contract").GetString());
        Assert.Equal(4096, root.GetProperty("limit").GetInt32());
        Assert.False(root.TryGetProperty("session", out _));
    }

    [Fact]
    public void The_stream_headers_say_the_same_as_the_hello()
    {
        var wire = new Wire(limit: 4096);
        wire.Connect();

        wire.Channel.Receive(Ready);

        var headers = wire.Channel.HelloHeaders();
        Assert.Equal("data", headers["Rask-Mode"]);
        Assert.Equal("page-proof", headers["rask-page"]);
        Assert.Equal("c1", headers["Rask-Contract"]);
        Assert.Equal("s1", headers["Rask-Session"]);
        Assert.Equal("4096", headers["Rask-Limit"]);
    }

    [Fact]
    public void A_call_made_before_the_server_is_ready_waits_and_leaves_once_with_its_key()
    {
        var wire = new Wire();
        wire.Connect();
        var early = wire.Channel.Call("Save", """{"n":1}""");
        var sentBeforeReady = wire.Sent.Count;

        wire.Channel.Receive(Ready);

        Assert.Equal(1, sentBeforeReady);
        var call = Assert.Single(wire.Frames(after: 1));
        Assert.Equal("call", call.GetProperty("type").GetString());
        Assert.Equal("Save", call.GetProperty("op").GetString());
        Assert.Equal(1, call.GetProperty("args").GetProperty("n").GetInt32());
        Assert.Equal("k1", call.GetProperty("key").GetString());
        Assert.Equal(early.Id, call.GetProperty("id").GetInt64());
        Assert.Equal("s1", wire.Channel.Session);
    }

    [Fact]
    public async Task After_a_drop_every_unanswered_call_goes_again_in_order_with_its_id_and_key()
    {
        var wire = new Wire();
        wire.Connect();
        wire.Channel.Receive(Ready);
        var first = wire.Channel.Call("Save", """{"n":1}""");
        var second = wire.Channel.Query("List", """{"page":2}""");
        var third = wire.Channel.Call("Delete", """{"n":3}""");
        wire.Channel.Receive($$"""{"type":"reply","id":{{first.Id}},"ok":"saved"}""");
        wire.Channel.Closed();
        var madeWhileDown = wire.Channel.Call("Rename", """{"n":4}""");
        wire.Sent.Clear();

        wire.Connect();
        wire.Channel.Receive(Ready);

        var again = wire.Frames(after: 1);
        Assert.Equal(["List", "Delete", "Rename"], again.Select(static f => f.GetProperty("op").GetString()).ToArray());
        Assert.Equal(["query", "call", "call"], again.Select(static f => f.GetProperty("type").GetString()).ToArray());
        Assert.False(again[0].TryGetProperty("key", out _));
        Assert.Equal("k2", again[1].GetProperty("key").GetString());
        Assert.Equal([second.Id, third.Id, madeWhileDown.Id], again.Select(static f => f.GetProperty("id").GetInt64()).ToArray());
        Assert.Equal("saved", Assert.IsType<DataAnswer.Ok>(await first.Answer).Value.GetString());
    }

    [Fact]
    public void The_next_hello_asks_for_the_same_channel_back()
    {
        var wire = new Wire();
        wire.Connect();
        wire.Channel.Receive(Ready);
        wire.Channel.Closed();
        wire.Sent.Clear();

        wire.Connect();

        using var hello = JsonDocument.Parse(wire.Sent[0]);
        Assert.Equal("s1", hello.RootElement.GetProperty("session").GetString());
    }

    [Fact]
    public async Task An_answer_settles_its_call_once_and_a_late_duplicate_is_passed_over()
    {
        var wire = new Wire();
        wire.Connect();
        wire.Channel.Receive(Ready);
        var list = wire.Channel.Query("List", null);
        _ = wire.Channel.Call("Save", null);

        wire.Channel.Receive($$"""{"type":"reply","id":{{list.Id}},"ok":[1,2]}""");
        wire.Channel.Receive($$"""{"type":"reply","id":{{list.Id}},"ok":"late duplicate"}""");

        var answer = Assert.IsType<DataAnswer.Ok>(await list.Answer);
        Assert.Equal(2, answer.Value.GetArrayLength());
        Assert.Equal(1, wire.Channel.Waiting);
    }

    [Fact]
    public async Task Each_kind_of_answer_reaches_its_call()
    {
        var wire = new Wire();
        wire.Connect();
        wire.Channel.Receive(Ready);
        var calls = Enumerable.Range(0, 4).Select(_ => wire.Channel.Call("Op", "{}")).ToArray();

        wire.Channel.Receive($$"""{"type":"reply","id":{{calls[0].Id}},"ok":null}""");
        wire.Channel.Receive($$$"""{"type":"reply","id":{{{calls[1].Id}}},"refused":{"kind":"Conflict","sentence":"Taken."}}""");
        wire.Channel.Receive($$$"""{"type":"reply","id":{{{calls[2].Id}}},"fault":{"reference":"K7WQ2MZP"}}""");
        wire.Channel.Receive($$"""{"type":"reply","id":{{calls[3].Id}},"unknown":true}""");

        Assert.Equal(JsonValueKind.Null, Assert.IsType<DataAnswer.Ok>(await calls[0].Answer).Value.ValueKind);
        Assert.Equal(new DataAnswer.Refused("Conflict", "Taken."), await calls[1].Answer);
        Assert.Equal(new DataAnswer.Fault("K7WQ2MZP"), await calls[2].Answer);
        Assert.Same(DataAnswer.NotKnown, await calls[3].Answer);
        Assert.Equal(0, wire.Channel.Waiting);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("42")]
    [InlineData("""{"type":"reply","id":"1","ok":1}""")]
    [InlineData("""{"type":7}""")]
    [InlineData("""{"type":"push","id":1}""")]
    public void A_frame_that_is_not_the_channels_is_passed_over(string frame)
    {
        var wire = new Wire();
        wire.Connect();
        wire.Channel.Receive(Ready);
        var call = wire.Channel.Call("Op", null);

        wire.Channel.Receive(frame);

        Assert.False(call.Answer.IsCompleted);
        Assert.Equal(1, wire.Channel.Waiting);
    }

    [Fact]
    public async Task A_cancelled_call_is_told_once_answers_cancelled_and_is_never_sent_again()
    {
        var wire = new Wire();
        wire.Connect();
        wire.Channel.Receive(Ready);
        var read = wire.Channel.Query("Slow", null);
        read.Cancel();
        read.Cancel();
        wire.Channel.Receive($$"""{"type":"reply","id":{{read.Id}},"ok":"too late"}""");
        var sentAfterCancel = wire.Frames(after: 1);
        wire.Channel.Closed();
        wire.Sent.Clear();

        wire.Connect();
        wire.Channel.Receive(Ready);

        Assert.Equal(["query", "cancel"], sentAfterCancel.Select(static f => f.GetProperty("type").GetString()).ToArray());
        Assert.Equal(read.Id, sentAfterCancel[1].GetProperty("id").GetInt64());
        Assert.Single(wire.Sent);
        Assert.Same(DataAnswer.Cancelled, await read.Answer);
        Assert.Equal(0, wire.Channel.Waiting);
    }

    [Fact]
    public async Task A_reply_in_parts_out_of_order_and_repeated_is_one_reply()
    {
        var wire = new Wire(limit: 128);
        wire.Connect();
        wire.Channel.Receive(Ready);
        var big = wire.Channel.Query("Big", null);
        var expected = string.Concat(Enumerable.Repeat("é😀", 40));
        var text = $$"""{"type":"reply","id":{{big.Id}},"ok":"{{expected}}"}""";
        string[] cut = [text[..30], text[30..62], text[62..]];

        wire.Channel.Receive(Part(big.Id, 2, 3, cut[2]));
        wire.Channel.Receive(Part(big.Id, 0, 3, cut[0]));
        wire.Channel.Receive(Part(big.Id, 0, 3, cut[0]));
        var waitingBeforeLast = wire.Channel.Waiting;
        wire.Channel.Receive(Part(big.Id, 1, 3, cut[1]));

        Assert.Equal(1, waitingBeforeLast);
        Assert.Equal(expected, Assert.IsType<DataAnswer.Ok>(await big.Answer).Value.GetString());
        Assert.Equal(0, wire.Channel.Waiting);
    }

    [Fact]
    public async Task A_drop_mid_reply_drops_the_pieces_so_far_and_the_whole_reply_comes_again()
    {
        var wire = new Wire(limit: 128);
        wire.Connect();
        wire.Channel.Receive(Ready);
        var torn = wire.Channel.Query("Big", null);
        var text = $$"""{"type":"reply","id":{{torn.Id}},"ok":"whole"}""";
        wire.Channel.Receive(Part(torn.Id, 0, 2, text[..10]));
        wire.Channel.Closed();
        wire.Connect();
        wire.Channel.Receive(Ready);

        wire.Channel.Receive(Part(torn.Id, 1, 2, text[10..]));
        var waitingAfterHalf = wire.Channel.Waiting;
        wire.Channel.Receive(Part(999, 0, 1, "{}"));
        wire.Channel.Receive(Part(torn.Id, 5, 2, "x"));
        wire.Channel.Receive(Part(torn.Id, 0, 2, text[..10]));

        Assert.Equal(1, waitingAfterHalf);
        Assert.Equal("whole", Assert.IsType<DataAnswer.Ok>(await torn.Answer).Value.GetString());
        Assert.Equal(0, wire.Channel.Waiting);
    }

    [Fact]
    public void Another_contract_asks_the_page_to_rebuild_and_sends_nothing()
    {
        var wire = new Wire();
        wire.Connect();
        _ = wire.Channel.Call("Save", "{}");

        wire.Channel.Receive("""{"type":"rebuild","contract":"c2"}""");

        Assert.Equal("c2", Assert.Single(wire.Rebuilt));
        Assert.Single(wire.Sent);
        Assert.Equal(1, wire.Channel.Waiting);
    }

    [Fact]
    public void The_pending_table_keeps_the_order_calls_were_made_and_settles_each_once()
    {
        var pending = new DataPending();
        pending.Add(3, "c3");
        pending.Add(1, "c1");
        pending.Add(2, "c2");

        var settledOnce = pending.Settle(1);
        var settledTwice = pending.Settle(1);

        Assert.Equal(["c3", "c2"], pending.Again().ToArray());
        Assert.Equal(2, pending.Count);
        Assert.True(settledOnce);
        Assert.False(settledTwice);
        Assert.True(pending.Holds(2));
        Assert.False(pending.Holds(1));
    }

    // A part frame; its data is JSON text, so only its quotes need escaping.
    private static string Part(long id, int seq, int of, string data)
    {
        var quoted = data.Replace("\"", "\\\"", StringComparison.Ordinal);
        return $$"""{"type":"part","id":{{id}},"seq":{{seq}},"of":{{of}},"data":"{{quoted}}"}""";
    }

    // One page's channel and the connection it talks on: what it sent, and the contracts it was told to rebuild for.
    private sealed class Wire
    {
        private int _keys;

        public Wire(int? limit = null) =>
            Channel = new DataChannelClient(new DataChannelOptions("c1", static () => "page-proof", Rebuilt.Add)
            {
                NewKey = () => $"k{++_keys}",
                Limit = limit,
            });

        public DataChannelClient Channel { get; }

        public List<string> Sent { get; } = [];

        public List<string> Rebuilt { get; } = [];

        public void Connect()
        {
            Channel.Opened(Sent.Add);
            Sent.Add(Channel.Hello());
        }

        public JsonElement[] Frames(int after) => [.. Sent.Skip(after).Select(static m => Parsed(m))];

        private static JsonElement Parsed(string frame)
        {
            using var document = JsonDocument.Parse(frame);
            return document.RootElement.Clone();
        }
    }
}
