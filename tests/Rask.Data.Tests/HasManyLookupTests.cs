using System.ComponentModel.DataAnnotations;
using Rask.Cqrs;

namespace Rask.Data.Tests;

/// <summary>A cubby's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct CubbyId(Guid Value);

/// <summary>A cubby of a wall, named in a refusal by its own [Display].</summary>
[Display(Name = "Cubby hole")]
public sealed class Cubby : Entity<CubbyId>
{
    private Cubby() { } // EF materialization

    public string Label { get; private set; } = "";

    internal static Cubby Labelled(string label) => new() { Id = CubbyId.Create(), Label = label };
}

/// <summary>A wall and its cubbies: what the typed-id lookup reads.</summary>
public sealed class Wall : Aggregate<Guid>
{
    private Wall() { } // EF materialization

    public HasMany<Cubby> Cubbies { get; } = [];

    internal static Wall With(params string[] labels)
    {
        var wall = new Wall { Id = Guid.CreateVersion7() };
        foreach (var label in labels)
        {
            wall.Cubbies.Add(Cubby.Labelled(label));
        }

        return wall;
    }

    // A cubby refused by its place: the lambda names it as the form does.
    internal void RefuseCubby(int place) => Refuse.At(() => Cubbies.At(place).Label, "Taken.");
}

// HasMany<TChild>[id] and Find(id): a child by its typed id, refused or asked for.
public sealed class HasManyLookupTests
{
    [Fact]
    public void A_typed_id_finds_its_child_whatever_its_position()
    {
        var wall = Wall.With("top", "middle", "bottom");
        var middle = wall.Cubbies.At(1).Id;

        var cubby = wall.Cubbies[middle];

        Assert.Equal("middle", cubby.Label);
    }

    [Fact]
    public void A_missing_id_refuses_the_operation_naming_the_child()
    {
        var wall = Wall.With("top");
        var nowhere = CubbyId.Create();

        var refused = Assert.Throws<RaskValidationException>(() => wall.Cubbies[nowhere]);

        Assert.Equal("No such cubby hole.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public void Find_answers_null_for_a_missing_id_and_the_child_for_a_held_one()
    {
        var wall = Wall.With("top", "bottom");
        var bottom = wall.Cubbies.At(1).Id;

        var (held, missing) = (wall.Cubbies.Find(bottom), wall.Cubbies.Find(CubbyId.Create()));

        Assert.Equal("bottom", held?.Label);
        Assert.Null(missing);
    }

    [Fact]
    public void A_place_read_with_At_in_a_field_lambda_is_named_as_an_index()
    {
        var wall = Wall.With("top", "bottom");

        var refused = Assert.Throws<RaskValidationException>(() => wall.RefuseCubby(1));

        Assert.Equal(["Cubbies[1].Label"], Assert.Single(refused.Failures).Fields);
    }
}
