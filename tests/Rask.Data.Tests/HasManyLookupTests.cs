using System.ComponentModel.DataAnnotations;
using Rask.Wire;

namespace Rask.Data.Tests;

/// <summary>A shelf's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct ShelfId(Guid Value);

/// <summary>A shelf of a rack, named in a refusal by its own [Display].</summary>
[Display(Name = "Shelf slot")]
public sealed class Shelf : Entity<ShelfId>
{
    private Shelf() { } // EF materialization

    public string Label { get; private set; } = "";

    internal static Shelf Labelled(string label) => new() { Id = ShelfId.Create(), Label = label };
}

/// <summary>A rack and its shelves: what the typed-id lookup reads.</summary>
public sealed class Rack : Aggregate<Guid>
{
    private Rack() { } // EF materialization

    public HasMany<Shelf> Shelves { get; } = [];

    internal static Rack With(params string[] labels)
    {
        var rack = new Rack { Id = Guid.CreateVersion7() };
        foreach (var label in labels)
        {
            rack.Shelves.Add(Shelf.Labelled(label));
        }

        return rack;
    }

    // A shelf refused by its place: the lambda names it as the form does.
    internal void RefuseShelf(int place) => Refuse.At(() => Shelves.At(place).Label, "Taken.");
}

// HasMany<TChild>[id] and Find(id): a child by its typed id, refused or asked for.
public sealed class HasManyLookupTests
{
    [Fact]
    public void A_typed_id_finds_its_child_whatever_its_position()
    {
        var rack = Rack.With("top", "middle", "bottom");
        var middle = rack.Shelves.At(1).Id;

        var shelf = rack.Shelves[middle];

        Assert.Equal("middle", shelf.Label);
    }

    [Fact]
    public void A_missing_id_refuses_the_operation_naming_the_child()
    {
        var rack = Rack.With("top");
        var nowhere = ShelfId.Create();

        var refused = Assert.Throws<RaskValidationException>(() => rack.Shelves[nowhere]);

        Assert.Equal("No such shelf slot.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public void Find_answers_null_for_a_missing_id_and_the_child_for_a_held_one()
    {
        var rack = Rack.With("top", "bottom");
        var bottom = rack.Shelves.At(1).Id;

        var (held, missing) = (rack.Shelves.Find(bottom), rack.Shelves.Find(ShelfId.Create()));

        Assert.Equal("bottom", held?.Label);
        Assert.Null(missing);
    }

    [Fact]
    public void A_place_read_with_At_in_a_field_lambda_is_named_as_an_index()
    {
        var rack = Rack.With("top", "bottom");

        var refused = Assert.Throws<RaskValidationException>(() => rack.RefuseShelf(1));

        Assert.Equal(["Shelves[1].Label"], Assert.Single(refused.Failures).Fields);
    }
}
