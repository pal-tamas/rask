using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;

namespace Rask.UiTests.Components;

/// <summary>
///     A ship's manifest: an aggregate with a lifecycle whose items are written one at a time, through its own verbs —
///     <c>AddItem</c>, <c>ChangeItem</c>, <c>RemoveItem</c> — which the request of any other operation of it holds as rows.
/// </summary>
public sealed partial class Manifest : Aggregate<int>, IVersioned
{
    /// <summary>What <see cref="ChangeItem" /> and <see cref="AddItem" /> refuse thirteen crates with.</summary>
    public const string Unlucky = "Thirteen crates is bad luck.";

    /// <summary>What <see cref="RemoveItem" /> refuses to unload the ballast with.</summary>
    public const string Ballast = "The ballast stays aboard.";

    private Manifest() { }

    /// <summary>The ship.</summary>
    public string Ship { get; private set; } = "";

    /// <summary>What it carries.</summary>
    public HasMany<ManifestItem> Items { get; } = [];

    /// <summary>Whether it is in port.</summary>
    public bool Docked { get; private set; }

    /// <summary>Brings it into port: an operation whose form never touches the rows.</summary>
    public void Dock() => Docked = true;

    /// <summary>Renames the ship: the operation whose request the items ride on.</summary>
    /// <param name="ship">The new name.</param>
    public void Rename(string ship) => Ship = ship;

    /// <summary>Takes a cargo aboard.</summary>
    /// <param name="cargo">What it is.</param>
    /// <param name="crates">How many crates.</param>
    public void AddItem(string cargo, int crates)
    {
        ManifestLog.Called.Add("add " + cargo);
        Lucky(crates);
        Items.Add(ManifestItem.For(cargo, crates));
    }

    /// <summary>Recounts one item.</summary>
    /// <param name="item">The item.</param>
    /// <param name="crates">How many crates now.</param>
    public void ChangeItem(Guid item, int crates)
    {
        Lucky(crates);
        foreach (var held in Items.Where(i => i.Id == item))
        {
            ManifestLog.Called.Add("change " + held.Cargo);
            held.Recount(crates);
        }
    }

    /// <summary>Unloads one item.</summary>
    /// <param name="item">The item.</param>
    public void RemoveItem(Guid item)
    {
        foreach (var held in Items.Where(i => i.Id == item).ToList())
        {
            ManifestLog.Called.Add("remove " + held.Cargo);
            if (string.Equals(held.Cargo, "Ballast", StringComparison.Ordinal))
            {
                throw new BallastStays();
            }

            Items.Remove(held);
        }
    }

    /// <summary>The items load back in the order they were taken aboard.</summary>
    /// <param name="builder">The manifest's mapping.</param>
    public static void Configure(EntityTypeBuilder<Manifest> builder) => builder.InOrder(m => m.Items);

    private static Manifest Create(string ship) => new() { Ship = ship };

    private static void Lucky(int crates)
    {
        if (crates == 13)
        {
            throw new UnluckyCount();
        }
    }
}

/// <summary>One cargo of a manifest.</summary>
public sealed class ManifestItem : Entity<Guid>
{
    private ManifestItem() { }

    /// <summary>What it is.</summary>
    public string Cargo { get; private set; } = "";

    /// <summary>How many crates.</summary>
    public int Crates { get; private set; }

    internal static ManifestItem For(string cargo, int crates) => new() { Cargo = cargo, Crates = crates };

    internal void Recount(int crates) => Crates = crates;
}

/// <summary>Thirteen crates: refused by the verb, told under its row.</summary>
public sealed class UnluckyCount : Conflict
{
    /// <inheritdoc />
    public override string Sentence => Manifest.Unlucky;
}

/// <summary>The ballast: refused by the remove verb, told about the whole form, as its row is gone.</summary>
public sealed class BallastStays : Conflict
{
    /// <inheritdoc />
    public override string Sentence => Manifest.Ballast;
}

/// <summary>Every verb a manifest ran, in order: what a test reads to see which rows called what.</summary>
public static class ManifestLog
{
    /// <summary>The verbs called, each with the cargo it was called for.</summary>
    public static List<string> Called { get; } = [];
}

/// <summary>
///     A ship's log: entries are only ever added — <c>AddEntry</c>, asynchronous and for the captain alone — with no
///     <c>ChangeEntry</c> and no <c>RemoveEntry</c>, so a row changed or taken away is refused.
/// </summary>
public sealed partial class Logbook : Aggregate<int>, IVersioned
{
    /// <summary>The role <see cref="AddEntry" /> asks.</summary>
    public const string Captain = "Captain";

    private Logbook() { }

    /// <summary>Who signs it.</summary>
    public string Signer { get; private set; } = "";

    /// <summary>What was written in it.</summary>
    public HasMany<LogEntry> Entries { get; } = [];

    /// <summary>Signs the log: the operation whose form the entries ride on.</summary>
    /// <param name="signer">Who signs.</param>
    public void Sign(string signer) => Signer = signer;

    /// <summary>Writes an entry: the captain's alone.</summary>
    /// <param name="text">What happened.</param>
    [Microsoft.AspNetCore.Authorization.Authorize(Roles = Captain)]
    public async Task AddEntry(string text)
    {
        await Task.Yield();
        Entries.Add(LogEntry.For(text));
    }

    /// <summary>The entries load back in the order they were written.</summary>
    /// <param name="builder">The log's mapping.</param>
    public static void Configure(EntityTypeBuilder<Logbook> builder) => builder.InOrder(l => l.Entries);

    private static Logbook Create(string signer) => new() { Signer = signer };
}

/// <summary>One entry of a log.</summary>
public sealed class LogEntry : Entity<Guid>
{
    private LogEntry() { }

    /// <summary>What happened.</summary>
    public string Text { get; private set; } = "";

    internal static LogEntry For(string text) => new() { Text = text };
}
