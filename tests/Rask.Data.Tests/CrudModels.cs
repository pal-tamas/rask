using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

// An aggregate named as Rails and Laravel name the writes: a private Create, its Update (IUpdatable), Delete
// (IDeletable) and a step of its own; making or updating one takes a quartermaster (CrudEntryTests).
public sealed class Galleon : Aggregate<Guid>, IVersioned, IUpdatable, IDeletable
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
    private static Galleon Create(string name, int guns) => new() { Id = Guid.CreateVersion7(), Name = name, Guns = guns };
}
