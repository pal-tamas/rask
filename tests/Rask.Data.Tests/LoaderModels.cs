using Microsoft.AspNetCore.Authorization;

namespace Rask.Data.Tests;

/// <summary>A cask's mark, at most eight characters: a value object's rule, asked as it is made.</summary>
public sealed partial record CaskMark(string Value) : Text(Value, MaxLength: 8);

/// <summary>What a cask's factory raises.</summary>
public sealed record CaskLoaded(Guid Id, string Mark) : IEvent;

// The aggregate a loader makes many of, carrying every rule a Create asks: its tenant (IBelongsTo), the role its Create
// names, a value object made by the factory, a Validate() over its members, and an event the factory raises
// (LoaderBatchTests, BulkRulesTests).
public sealed class Cask : Aggregate<Guid>, IVersioned, IBelongsTo<GuidShop>
{
    public const string TooHeavy = "A cask weighs at most 1000 kg.";

#pragma warning disable CS8618 // EF materializes Mark; RASKSUP004 spares it in a build, but the format check runs no suppressor
    private Cask() { } // EF materialization
#pragma warning restore CS8618

    public Guid? TenantId { get; private set; }

    public CaskMark Mark { get; private set; }

    public int Weight { get; private set; }

    public void Weigh(int weight) => Weight = weight;

    // A loader that reads whose cask it is passes the tenant; every other caller leaves it to the stamp.
    [Authorize(Roles = "Stevedore")]
    public static Task<Cask> Create(string mark, int weight, Guid? tenant) => Create<Cask>(() => Built(mark, weight, tenant));

    // The tests' unsaved cask, past the opener's roles.
    internal static Cask Built(string mark, int weight, Guid? tenant)
    {
        var cask = new Cask { Mark = CaskMark.Create(mark), Weight = weight, TenantId = tenant };
        cask.Raise(new CaskLoaded(cask.Id, mark));
        return cask;
    }

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Weight > 1000)
        {
            yield return Problem.At(Weight, TooHeavy);
        }
    }
}
