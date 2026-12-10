using System.Text;
using System.Text.Json;
using Rask.Server.DataMode;

namespace Rask.Server.Tests.DataMode;

/// <summary>
///     What the data channel's parts are made of, at their edges: the contract hash, a reply's pieces, the page's
///     limit, and the replay memory's size and age.
/// </summary>
public sealed class DataChannelPiecesTests
{
    private static readonly DataCallHandler Nothing = _ => ValueTask.FromResult<DataReply>(DataReply.Done);

    [Fact]
    public void The_contract_follows_the_calls_and_their_kinds_not_the_order_they_were_registered_in()
    {
        var ab = new DataCalls([new("A", DataCallKind.Read, Nothing), new("B", DataCallKind.Write, Nothing)]);

        var ba = new DataCalls([new("B", DataCallKind.Write, Nothing), new("A", DataCallKind.Read, Nothing)]);
        var kindChanged = new DataCalls([new("A", DataCallKind.Write, Nothing), new("B", DataCallKind.Write, Nothing)]);
        var callAdded = new DataCalls([new("A", DataCallKind.Read, Nothing), new("B", DataCallKind.Write, Nothing), new("C", DataCallKind.Read, Nothing)]);

        Assert.Equal(ab.Contract, ba.Contract);
        Assert.NotEqual(ab.Contract, kindChanged.Contract);
        Assert.NotEqual(ab.Contract, callAdded.Contract);
        Assert.Equal(16, ab.Contract.Length);
    }

    [Fact]
    public void A_host_with_no_calls_still_has_a_contract_and_knows_no_op()
    {
        var calls = new DataCalls([]);

        var found = calls.Find("Anything");

        Assert.Null(found);
        Assert.Equal(16, calls.Contract.Length);
    }

    [Fact]
    public void A_call_registered_twice_is_refused_at_startup()
    {
        DataCallRegistration[] twice = [new("A", DataCallKind.Read, Nothing), new("A", DataCallKind.Write, Nothing)];

        var thrown = Assert.Throws<InvalidOperationException>(() => new DataCalls(twice));

        Assert.Contains("'A'", thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, DataFrames.DefaultPieceChars)]
    [InlineData(0L, DataFrames.DefaultPieceChars)]
    [InlineData(-5L, DataFrames.DefaultPieceChars)]
    [InlineData(1L, DataFrames.MinimumPieceChars)]
    [InlineData(128L, DataFrames.MinimumPieceChars)]
    [InlineData(1000L, 500)]
    [InlineData(long.MaxValue, DataFrames.DefaultPieceChars)]
    public void The_piece_size_is_half_the_pages_limit_within_its_bounds(long? limit, int expected)
    {
        var size = DataFrames.PieceCharsFor(limit);

        Assert.Equal(expected, size);
    }

    [Fact]
    public void A_frame_that_fits_goes_as_it_is()
    {
        var frame = DataFrames.Reply(1, DataReply.Done);

        var pieces = DataFrames.Pieces(1, frame, frame.Length);

        Assert.Same(frame, Assert.Single(pieces));
    }

    [Fact]
    public void A_frame_one_byte_too_large_is_cut_and_the_pieces_join_back_to_it()
    {
        var frame = DataFrames.Reply(4, new DataReply.Ok(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new string('x', 200)))));

        var pieces = DataFrames.Pieces(4, frame, frame.Length - 1);

        Assert.Equal(2, pieces.Count);
        Assert.Equal(Encoding.UTF8.GetString(frame), Joined(pieces));
    }

    [Fact]
    public void A_piece_never_ends_between_the_two_halves_of_a_surrogate_pair()
    {
        var frame = Encoding.UTF8.GetBytes("{\"ok\":\"" + string.Concat(Enumerable.Repeat("😀", 50)) + "\"}");

        var pieces = DataFrames.Pieces(2, frame, 64);

        Assert.All(pieces, p => Assert.False(char.IsHighSurrogate(Data(p)[^1])));
        Assert.All(pieces, p => Assert.False(char.IsLowSurrogate(Data(p)[0])));
        Assert.Equal(Encoding.UTF8.GetString(frame), Joined(pieces));
    }

    [Fact]
    public void Each_piece_names_its_call_its_place_and_how_many_there_are()
    {
        var frame = Encoding.UTF8.GetBytes(new string('a', 300));

        var pieces = DataFrames.Pieces(77, frame, 100);

        Assert.Equal(3, pieces.Count);
        Assert.All(pieces.Select((p, i) => (Doc: JsonDocument.Parse(p).RootElement, Index: i)), x =>
        {
            Assert.Equal("part", x.Doc.GetProperty("type").GetString());
            Assert.Equal(77, x.Doc.GetProperty("id").GetInt64());
            Assert.Equal(x.Index, x.Doc.GetProperty("seq").GetInt32());
            Assert.Equal(3, x.Doc.GetProperty("of").GetInt32());
        });
    }

    [Fact]
    public void Every_kind_of_reply_is_written_in_its_own_member()
    {
        var replies = new[]
        {
            DataReply.Of(JsonDocument.Parse("{\"n\":1}").RootElement),
            new DataReply.Refused("Conflict", "Taken."),
            new DataReply.Fault("K7WQ2MZP"),
            DataReply.NotKnown,
        };

        var written = replies.Select(r => JsonDocument.Parse(DataFrames.Reply(5, r)).RootElement).ToArray();

        Assert.Equal(1, written[0].GetProperty("ok").GetProperty("n").GetInt32());
        Assert.Equal("Taken.", written[1].GetProperty("refused").GetProperty("sentence").GetString());
        Assert.Equal("K7WQ2MZP", written[2].GetProperty("fault").GetProperty("reference").GetString());
        Assert.True(written[3].GetProperty("unknown").GetBoolean());
        Assert.All(written, w => Assert.Equal(5, w.GetProperty("id").GetInt64()));
    }

    [Fact]
    public async Task A_key_claimed_twice_is_one_answer_and_the_second_claimer_owns_nothing()
    {
        var cache = new DataReplayCache();
        var first = cache.Claim("ann", "k", out var owned);

        var second = cache.Claim("ann", "k", out var notOwned);
        owned!.SetResult(DataReply.Done);

        Assert.Null(notOwned);
        Assert.Same(first, second);
        Assert.Same(DataReply.Done, await second);
    }

    [Fact]
    public void The_same_key_from_another_user_or_no_user_is_another_entry()
    {
        var cache = new DataReplayCache();
        cache.Claim("ann", "k", out _);

        cache.Claim("bob", "k", out var bobs);
        cache.Claim(null, "k", out var nobodys);

        Assert.NotNull(bobs);
        Assert.NotNull(nobodys);
        Assert.Equal(3, cache.Count);
    }

    [Fact]
    public void Past_its_capacity_the_least_recently_used_answer_goes_first()
    {
        var cache = new DataReplayCache(capacity: 2);
        cache.Claim("ann", "a", out _);
        cache.Claim("ann", "b", out _);
        cache.Claim("ann", "a", out _);

        cache.Claim("ann", "c", out _);
        cache.Claim("ann", "a", out var aAgain);
        cache.Claim("ann", "b", out var bAgain);

        Assert.Null(aAgain);
        Assert.NotNull(bAgain);
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public async Task An_answer_older_than_its_lifetime_is_forgotten()
    {
        var cache = new DataReplayCache(lifetime: TimeSpan.FromMilliseconds(20));
        _ = cache.Claim("ann", "k", out var owned);
        owned!.SetResult(DataReply.Done);

        await Task.Delay(60, TestContext.Current.CancellationToken);
        _ = cache.Claim("ann", "k", out var again);

        Assert.NotNull(again);
    }

    [Fact]
    public async Task A_forgotten_entry_answers_nothing_and_its_key_is_free_again()
    {
        var cache = new DataReplayCache();
        var answer = cache.Claim("ann", "k", out var owned);

        cache.Forget("ann", "k", owned!);
        _ = cache.Claim("ann", "k", out var again);

        Assert.Null(await answer);
        Assert.NotNull(again);
    }

    [Fact]
    public void Forgetting_an_entry_someone_else_now_owns_leaves_it()
    {
        var cache = new DataReplayCache(lifetime: TimeSpan.Zero);
        cache.Claim("ann", "k", out var stale);
        cache.Claim("ann", "k", out var current);

        cache.Forget("ann", "k", stale!);

        Assert.NotNull(current);
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public void The_generated_codes_entry_point_is_hidden_from_completion_and_checks_its_arguments()
    {
        var hidden = typeof(DataCallSites).GetCustomAttributes(typeof(System.ComponentModel.EditorBrowsableAttribute), false);

        var empty = Record.Exception(() => DataCallSites.Register(
            new Microsoft.Extensions.DependencyInjection.ServiceCollection(), "", writes: false,
            (_, _, _, _) => ValueTask.FromResult<ReadOnlyMemory<byte>>("null"u8.ToArray())));

        Assert.Equal(System.ComponentModel.EditorBrowsableState.Never,
            Assert.IsType<System.ComponentModel.EditorBrowsableAttribute>(Assert.Single(hidden)).State);
        Assert.IsType<ArgumentException>(empty);
    }

    private static string Data(byte[] piece) => JsonDocument.Parse(piece).RootElement.GetProperty("data").GetString()!;

    private static string Joined(IReadOnlyList<byte[]> pieces) => string.Concat(pieces.Select(Data));
}
