#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Querying;

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

/// <summary>
///     What a save has a page read is read once it is the page's turn, or left to its next render, and never forgotten: the
///     host's turn is the test's here, so another save falls exactly where it hurts.
/// </summary>
public sealed partial class ReadsBeforeDrawingTests
{
    [Fact]
    public async Task What_a_save_outdates_as_the_turn_of_anothers_read_ends_is_read_in_a_turn_of_its_own()
    {
        using var session = new TurnSession();
        var (rows, notes) = (new CountedQuery(), new CountedQuery());
        var notesTurn = new TaskCompletionSource();
        session.Turns.Enqueue(async read =>
        {
            await read();
            session.Turns.Enqueue(async readNotes =>
            {
                await notesTurn.Task;
                await readNotes();
            });
            session.ReadBeforeDrawing(notes);
        });

        session.ReadBeforeDrawing(rows);
        notesTurn.SetResult();

        await WaitFor.True(() => notes.Reads + notes.Left > 0, "the second save's query is read or left");
        Assert.Equal((1, 1, 0), (rows.Reads, notes.Reads, notes.Left));
    }

    [Fact]
    public async Task A_turn_that_fails_leaves_its_reads_to_the_next_render_and_the_next_saves_read_has_one_of_its_own()
    {
        using var session = new TurnSession();
        var (rows, notes) = (new CountedQuery(), new CountedQuery());
        session.Turns.Enqueue(static _ => throw new InvalidOperationException("Who the reader is could not be asked."));
        session.Turns.Enqueue(static read => read());

        session.ReadBeforeDrawing(rows);
        session.ReadBeforeDrawing(notes);

        await WaitFor.True(() => rows.Left + notes.Reads == 2, "the first is left and the second read");
        Assert.Equal((0, 1), (rows.Reads, rows.Left));
    }

    private sealed partial class Empty : Component
    {
        protected override Component? Render() => P["empty"];
    }

    /// <summary>A session whose turns the test hands out, in order.</summary>
    private sealed class TurnSession()
        : LiveSessionBase(new Empty(), new ServiceCollection().BuildServiceProvider(), LiveDiffMode.DisabledFull)
    {
        public Queue<Func<Func<Task>, Task>> Turns { get; } = [];

        private protected override Task RunReadsAsync(Func<Task> read, Action leave) => Turns.Dequeue()(read);

        protected override Task RequestRenderInternalAsync(bool publishOnly) => Task.CompletedTask;

        protected override Task RenderInScopeCoreAsync() => Task.CompletedTask;

        protected override ValueTask SendFrameAsync(ReadOnlyMemory<byte> frame) => default;

        protected override void Dispose(bool disposing)
        {
        }
    }

    /// <summary>A query that counts what it is told to do.</summary>
    private sealed class CountedQuery : ILiveQuery
    {
        public int Reads { get; private set; }

        public int Left { get; private set; }

        public Component Owner { get; } = new Empty();

        public object? Shown => null;

        public long ShownAt => 0;

        public IReadOnlyList<ShownNote>? Notes => null;

        public Task ReadOutdated()
        {
            Reads++;
            return Task.CompletedTask;
        }

        public void LeaveToTheNextRender() => Left++;

        public bool Hears(object e) => false;

        public void Outdated(long change, DateTimeOffset at)
        {
        }

        public void Forget()
        {
        }

        public void Leave()
        {
        }

        public Task Reload() => Task.CompletedTask;

        public Task Heard(DateTimeOffset at) => Task.CompletedTask;

        public Task ReadOwed() => Task.CompletedTask;

        public void Note(ShownNote note)
        {
        }
    }
}
