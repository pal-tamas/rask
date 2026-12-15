namespace Rask.Data.Tests;

// A crate with slots: each of its hooks writes down when it is asked, and refuses what its path forbids
// (LifecycleHookTests).
public sealed class HookCrate : Aggregate<Guid>, IVersioned
{
    public const string NeedsLabel = "A crate needs a label.";
    public const string TooBig = "A new crate holds 100 at most.";
    public const string NeverShrinks = "A crate never shrinks.";
    public const string SealedStays = "A sealed crate stays as it is.";
    public const string SealedKept = "A sealed crate is kept.";

    private readonly List<HookSlot> _slots = [];

    private HookCrate() { } // EF materialization

    public string Label { get; private set; } = "";

    public int Capacity { get; private set; }

    public bool Sealed { get; private set; }

    public IReadOnlyCollection<HookSlot> Slots => _slots;

    // What each hook was asked, in order — "Crate.Updating:Capacity" names what Updating(changed) was told — for the tests.
    internal static List<string> Asked { get; } = [];

    // What changed.Was(() => Capacity) read last.
    internal static int? WasCapacity { get; set; }

    public static HookCrate Of(string label, int capacity) => new() { Label = label, Capacity = capacity };

    public void Resize(int capacity) => Capacity = capacity;

    public void Seal() => Sealed = true;

    public HookSlot Add(int units)
    {
        var slot = HookSlot.Holding(units);
        _slots.Add(slot);
        return slot;
    }

    public void Fill(Guid slot, int units) => _slots.Single(s => s.Id == slot).Hold(units);

    public void Remove(Guid slot) => _slots.Remove(_slots.Single(s => s.Id == slot));

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        Asked.Add("Crate.Saving");
        if (Label.Length == 0)
        {
            yield return Problem.At(Label, NeedsLabel);
        }
    }

    protected override async IAsyncEnumerable<Problem> Creating()
    {
        Asked.Add("Crate.Creating");
        if (Capacity > 100)
        {
            yield return Problem.At(Capacity, TooBig);
        }
    }

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        Asked.Add("Crate.Updating:" + string.Join(",", changed.Members));
        if (changed.Has(() => Capacity))
        {
            WasCapacity = changed.Was(() => Capacity);
            if (Capacity < WasCapacity)
            {
                yield return Problem.At(Capacity, NeverShrinks);
            }
        }

        if (Sealed && changed.AnyExcept(() => Sealed))
        {
            yield return Problem.Whole(SealedStays);
        }
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        await Task.Yield();
        Asked.Add("Crate.Deleting");
        if (Sealed)
        {
            yield return Problem.Whole(SealedKept);
        }
    }

    public new void Delete() => base.Delete();
}

// A slot of a crate: a child with every hook of its own.
public sealed class HookSlot : Entity<Guid>
{
    public const string NotBelowZero = "A slot holds none or more.";
    public const string OnlyFills = "A slot only fills.";
    public const string EmptyFirst = "Empty the slot first.";

    private HookSlot() { } // EF materialization

    public int Units { get; private set; }

    internal static HookSlot Holding(int units) => new() { Units = units };

    internal void Hold(int units) => Units = units;

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        HookCrate.Asked.Add("Slot.Saving");
        yield break;
    }

    protected override async IAsyncEnumerable<Problem> Creating()
    {
        HookCrate.Asked.Add("Slot.Creating");
        if (Units < 0)
        {
            yield return Problem.At(Units, NotBelowZero);
        }
    }

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        HookCrate.Asked.Add("Slot.Updating:" + string.Join(",", changed.Members));
        if (changed.Has(() => Units) && Units < changed.Was(() => Units))
        {
            yield return Problem.At(Units, OnlyFills);
        }
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        HookCrate.Asked.Add("Slot.Deleting");
        if (Units > 0)
        {
            yield return Problem.Whole(EmptyFirst);
        }
    }
}
