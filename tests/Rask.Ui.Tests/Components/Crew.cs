using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Rask.Data;
using Rask.Values;

namespace Rask.UiTests.Components;

/// <summary>
///     A crew member: the aggregate the editor tests edit. Its generated <c>Create</c> and <c>Update</c> take the same
///     field, so <c>Crew.Editor()</c> draws one form over <c>CrewInput</c>; its name in a heading is its
///     <c>[DisplayName]</c>.
/// </summary>
[DisplayName("Crew member")]
public sealed partial class Crew : Aggregate<int>, IVersioned
{
    /// <summary>The one whose delete <see cref="Deleting" /> refuses.</summary>
    public const string Captain = "Captain";

    /// <summary>What a refused delete says.</summary>
    public const string CaptainStays = "The captain stays.";

    private Crew() { }

    /// <summary>The crew member's name.</summary>
    [MaxLength(40)]
    public string Name { get; private set; } = "";

    /// <summary>What the extended openers below noted, "update {name}" or "delete {name}": that every path ran them.</summary>
    public static System.Collections.Concurrent.ConcurrentQueue<string> Opened { get; } = new();

    public static Task<Crew> Create(CreateRequest r) => Create<Crew>(r);

    /// <summary>The Update opener, extended: it notes the write, then maps the request.</summary>
    public void Update(UpdateRequest r)
    {
        Opened.Enqueue("update " + r.Name);
        base.Update(r);
    }

    /// <summary>The captain stays: what the editor's Delete tries first and shows.</summary>
#pragma warning disable S1144 // found by convention: the generated domain rules reach it, as every delete asks it
    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (string.Equals(Name, Captain, StringComparison.Ordinal))
        {
            yield return Problem.Whole(CaptainStays);
        }
    }
#pragma warning restore S1144

    /// <summary>The Delete opener, extended: it notes the delete, then deletes.</summary>
    public new void Delete()
    {
        Opened.Enqueue("delete " + Name);
        base.Delete();
    }
}
