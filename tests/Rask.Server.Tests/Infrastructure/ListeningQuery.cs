#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Querying;

namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     Stands where a component's query does: registered as reading some aggregates, and told each save of them that
///     outdates it. Every save in the process is heard: read a type no other test writes.
/// </summary>
internal sealed class ListeningQuery : ILiveQuery, IDisposable
{
    private readonly Type[] _reads;

    private ListeningQuery(Type[] reads)
    {
        _reads = reads;
        LiveQueries.Add(this, reads);
    }

    public int Outdates { get; private set; }

    public Component Owner { get; } = new Blank();

    public static ListeningQuery Reading(params Type[] reads) => new(reads);

    public void Dispose() => LiveQueries.Remove(this, _reads);

    public bool Hears(object e) => false;

    public void Outdated(long change, DateTimeOffset at)
    {
        Outdates++;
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

    public object? Shown => null;

    public long ShownAt => 0;

    public IReadOnlyList<ShownNote>? Notes => null;

    public void Note(ShownNote note)
    {
        // Nothing is shown here: no page reads through it.
    }

    private sealed class Blank : Component;
}
