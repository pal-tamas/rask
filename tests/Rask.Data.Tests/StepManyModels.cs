using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

public readonly partial record struct WherryId(Guid Value);

/// <summary>A wherry's name, one of its kind.</summary>
public sealed partial record WherryName(string Value) : Text(Value, MaxLength: 20), Unique;

#pragma warning disable RCS1194, CA1710, S3376 // a refusal, named by what it says
/// <summary>The college's own wherry, nobody else's to take.</summary>
public sealed class NotYourWherry : Forbidden
#pragma warning restore RCS1194, CA1710, S3376
{
    public override string Sentence => "That wherry is the college's.";
}

/// <summary>A wherry on the river: each of its steps says no in another way.</summary>
public sealed partial class Wherry : Aggregate<WherryId>
{
    public const string Sunk = "It has sunk.";
    public const string TooLong = "Eight hours at most.";
    public const string Leaks = "It leaks.";
    public const string Kept = "A leaking wherry is kept until it is mended.";

    private Wherry() { }

    public WherryName Name { get; private set; }

    public int Hours { get; private set; }

    public bool IsSunk { get; private set; }

    public bool IsLeaking { get; private set; }

    public static Task<Wherry> Create(CreateRequest r) => Create<Wherry>(r);

    internal static Wherry Built(string name, bool sunk = false, bool leaking = false) =>
        new() { Name = WherryName.Create(name), IsSunk = sunk, IsLeaking = leaking };

    public void Take(int hours)
    {
        Conflict.When(IsSunk, Sunk);
        if (string.Equals(Name.Value, "Queens", StringComparison.Ordinal))
        {
            throw new NotYourWherry();
        }

        UnprocessableContent.When(Hours + hours > 8, () => hours, TooLong);
        Hours += hours;
    }

    /// <summary>What the save refuses: every one of them the same name.</summary>
    public void Rename(WherryName name) => Name = name;

    /// <summary>A step that hands itself back.</summary>
    public Wherry Bail()
    {
        Hours = 0;
        return this;
    }

    [Authorize(Roles = "Boatman")]
    public void Scuttle() => IsSunk = true;

    public new void Delete() => base.Delete();

    /// <summary>No refusal: a fault.</summary>
    public void Break() => throw new InvalidOperationException("The oar broke.");

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        await Task.CompletedTask;
        Conflict.When(IsLeaking && Hours > 0, Leaks);
        yield break;
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        await Task.CompletedTask;
        if (IsLeaking)
        {
            yield return Problem.Whole(Kept);
        }
    }
}
