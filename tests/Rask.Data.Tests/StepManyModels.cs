using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

public readonly partial record struct PuntId(Guid Value);

/// <summary>A punt's name, one of its kind.</summary>
public sealed partial record PuntName(string Value) : Text(Value, MaxLength: 20), Unique;

#pragma warning disable RCS1194, CA1710, S3376 // a refusal, named by what it says
/// <summary>The college's own punt, nobody else's to take.</summary>
public sealed class NotYourPunt : Forbidden
#pragma warning restore RCS1194, CA1710, S3376
{
    public override string Sentence => "That punt is the college's.";
}

/// <summary>A punt on the river: each of its steps says no in another way.</summary>
public sealed partial class Punt : Aggregate<PuntId>
{
    public const string Sunk = "It has sunk.";
    public const string TooLong = "Eight hours at most.";
    public const string Leaks = "It leaks.";
    public const string Kept = "A leaking punt is kept until it is mended.";

    private Punt() { }

    public PuntName Name { get; private set; }

    public int Hours { get; private set; }

    public bool IsSunk { get; private set; }

    public bool IsLeaking { get; private set; }

    public static Task<Punt> Create(CreateRequest r) => Create<Punt>(r);

    internal static Punt Built(string name, bool sunk = false, bool leaking = false) =>
        new() { Name = PuntName.Create(name), IsSunk = sunk, IsLeaking = leaking };

    public void Take(int hours)
    {
        Conflict.When(IsSunk, Sunk);
        if (string.Equals(Name.Value, "Queens", StringComparison.Ordinal))
        {
            throw new NotYourPunt();
        }

        UnprocessableContent.When(Hours + hours > 8, () => hours, TooLong);
        Hours += hours;
    }

    /// <summary>What the save refuses: every one of them the same name.</summary>
    public void Rename(PuntName name) => Name = name;

    /// <summary>A step that hands itself back.</summary>
    public Punt Bail()
    {
        Hours = 0;
        return this;
    }

    [Authorize(Roles = "Boatman")]
    public void Scuttle() => IsSunk = true;

    public new void Delete() => base.Delete();

    /// <summary>No refusal: a fault.</summary>
    public void Break() => throw new InvalidOperationException("The pole broke.");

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
