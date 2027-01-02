using System.ComponentModel;
using Rask.Data;
using Rask.Values;

namespace Rask.OldTests.Components;

/// <summary>
///     A crew member: the aggregate the forms over a request edit, one field in its <c>CreateRequest</c> and its
///     <c>UpdateRequest</c>.
/// </summary>
[DisplayName("Crew member")]
public sealed partial class Crew : Aggregate<int>
{
    /// <summary>The one whose delete <see cref="Deleting" /> refuses.</summary>
    public const string Captain = "Captain";

    /// <summary>What a refused delete says.</summary>
    public const string CaptainStays = "The captain stays.";

    /// <summary>The one name the create request's own rules (<see cref="IRules" />) refuse.</summary>
    public const string Mutineer = "Mutineer";

    /// <summary>What a mutineer's name is told, under Name.</summary>
    public const string NoMutineers = "No mutineers.";

    private Crew() { }

    /// <summary>The crew member's name.</summary>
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

    /// <summary>A name is at most 40 characters: what every save of a crew member asks.</summary>
#pragma warning disable S1144 // found by convention: the generated domain rules reach it, as every save asks it
    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Name.Length > 40)
        {
            yield return Problem.At(Name, Rules.TooLong(40));
        }
    }
#pragma warning restore S1144

    /// <summary>The captain stays: what a delete tries first and shows.</summary>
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

    /// <summary>The generated create request, given rules of its own across its members beside the aggregate.</summary>
    public sealed partial class CreateRequest : IRules
    {
        /// <inheritdoc />
        public async IAsyncEnumerable<Problem> Rules()
        {
            if (string.Equals(Name, Mutineer, StringComparison.Ordinal))
            {
                yield return Problem.At(Name, NoMutineers);
            }
        }
    }
}

/// <summary>The crew's database is told to Rask as the one in use: the tests over it run one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class CrewCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "crew";
}
