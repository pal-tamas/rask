using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

// An aggregate named as Rails and Laravel name the writes: a private Create, its Update, Delete and a step of its
// own; making or updating one takes a quartermaster (CrudEntryTests).
public sealed partial class Galleon : Aggregate<Guid>, IVersioned
{
    private Galleon() { } // EF materialization

    [Required, StringLength(10)]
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
    public static Task<Galleon> Create(string name, int guns) => Create<Galleon>(() => Built(name, guns));

    // The tests' unsaved galleon, past the opener's roles.
    internal static Galleon Built(string name, int guns) => new() { Name = name, Guns = guns };

    public new void Delete() => base.Delete();
}
