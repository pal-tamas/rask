using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// What a save moved, as the projection saw it: each changed meter's level before and after (ProjectionTests).
public sealed record MeterLevelsMoved(IReadOnlyList<(int? Before, int? After)> Levels, IReadOnlyList<string> Yards) : IEvent;

// A yard meter whose level and yard are projected; its label is not.
public sealed class LevelMeter : Aggregate<Guid>
{
    private LevelMeter() { } // EF materialization

    public string Yard { get; private set; } = "";

    public int Level { get; private set; }

    public string Label { get; private set; } = "";

    public static LevelMeter Fitted(string yard, int level) => new() { Yard = yard, Level = level };

    public void Read(int level) => Level = level;

    public void Move(string yard) => Yard = yard;

    public void Rename(string label) => Label = label;

    public static void Configure(EntityTypeBuilder<LevelMeter> builder) =>
        builder.Projects(
            g => new { g.Level, g.Yard },
            changed => new MeterLevelsMoved([.. changed.Select(r => (r.Before?.Level, r.After?.Level))], changed.Values(g => g.Yard)));
}
