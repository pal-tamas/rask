using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

// An aggregate named as Rails and Laravel name the writes: a private Create, its Update (IUpdatable), Delete
// (IDeletable) and a step of its own; making or updating one takes a quartermaster (CrudEntryTests).
public sealed partial class Galleon : Aggregate<Guid>, IVersioned, IUpdatable, IDeletable
{
    private Galleon() { } // EF materialization

    public string Name { get; private set; } = "";

    public int Guns { get; private set; }

    public bool Moored { get; private set; }

    [Authorize(Roles = "Quartermaster")]
    public void Update(string name) => Name = name;

    public void Arm(int guns) => Guns = guns;

    public void Moor() => Moored = true;

    public Galleon Rename(string name)
    {
        Name = name;
        return this;
    }

    [Authorize(Roles = "Quartermaster")]
    private static Galleon Create(string name, int guns) => new() { Name = name, Guns = guns };

    public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Galleon> builder) =>
        builder.Property(g => g.Name).HasMaxLength(10);

    /// <summary>What a galleon named Kraken is told, under Name: the create request's own rule.</summary>
    public const string NoKraken = "No galleon is named Kraken.";

    // The generated create request, with a rule of its own, asynchronous as a lookup would be: no galleon is named Kraken.
    public sealed partial class CreateRequest : IRules
    {
        public async IAsyncEnumerable<Problem> Rules()
        {
            await Task.Yield();
            if (string.Equals(Name, "Kraken", StringComparison.Ordinal))
            {
                yield return Problem.At(Name, NoKraken);
            }
        }
    }
}
