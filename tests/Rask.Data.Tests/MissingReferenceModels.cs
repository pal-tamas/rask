using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

public readonly partial record struct KilnId(Guid Value);

public readonly partial record struct VaseId(Guid Value);

public readonly partial record struct StudioId(Guid Value);

public readonly partial record struct GlazeId(Guid Value);

/// <summary>A kiln no tenant keeps: a reference to one is checked by its foreign key alone.</summary>
public sealed class Kiln : Aggregate<KilnId>
{
    private Kiln() { }

    public string Name { get; private set; } = "";

    internal static Kiln Built(string name) => new() { Id = KilnId.Create(), Name = name };
}

/// <summary>A vase, fired in a kiln — the save's foreign key the only check — and handed kilns and studios by its steps.</summary>
public sealed class Vase : Aggregate<VaseId>
{
    private Vase() { }

    public BelongsTo<Kiln>? FiredIn { get; private set; }

    public BelongsTo<Kiln>? Backup { get; private set; }

    [Display(Name = "Égető")]
    public BelongsTo<Kiln>? Kept { get; private set; }

    public int Firings { get; private set; }

    public int Shown { get; private set; }

    public static void Configure(EntityTypeBuilder<Vase> b) => b.Reference(v => v.Backup).WhenMissing("That kiln is gone.");

    internal static Vase Thrown(KilnId? kiln = null, KilnId? backup = null, KilnId? kept = null) =>
        new() { Id = VaseId.Create(), FiredIn = kiln, Backup = backup, Kept = kept };

    // A list of ids no column holds: only the entry can ask that they are there.
    public void Fire(IReadOnlyList<KilnId> kilns) => Firings += kilns.Count;

    public void Show(StudioId studio, KilnId? kiln) => Shown++;

    public void Log(IReadOnlyList<FiringRow> rows) => Firings += rows.Count;

    // Named by the property it writes: "No such égető."
    public void Keep(KilnId kept) => Kept = kept;

    // Named by its own [Display]: "No such kemence."
    public void Rest([Display(Name = "Kemence")] KilnId oven) => Firings++;

    private static Vase Throw(KilnId? kiln) => new() { Id = VaseId.Create(), FiredIn = kiln };
}

/// <summary>One firing of a list a vase's <c>Log</c> is handed.</summary>
public sealed record FiringRow(KilnId Kiln, int Hours);

/// <summary>A tenant's studio.</summary>
public sealed class Studio : Aggregate<StudioId>, IBelongsTo<GuidShop>
{
    private Studio() { }

    public string Name { get; private set; } = "";

    internal static Studio Opened(string name) => new() { Id = StudioId.Create(), Name = name };
}

/// <summary>A tenant's glaze, mixed at one of its studios.</summary>
public sealed class Glaze : Aggregate<GlazeId>, IBelongsTo<GuidShop>
{
    private Glaze() { }

    public BelongsTo<Studio>? MixedAt { get; private set; }

    internal static Glaze Mixed() => new() { Id = GlazeId.Create() };

    public void MoveTo(StudioId studio) => MixedAt = studio;
}
