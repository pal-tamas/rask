using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     A bollard, numbered on its pier: the pier and the number together are one bollard's, an index kept as EF Core's own
///     (ModelSentenceCultureTests).
/// </summary>
[Display(Name = "Bak")]
public sealed class Bollard : Aggregate<Guid>
{
    private Bollard() { } // EF materialization

    [Display(Name = "Móló")]
    public string Pier { get; private set; } = "";

    [Display(Name = "Szám")]
    public int Number { get; private set; }

    internal static Bollard On(string pier, int number) => new() { Pier = pier, Number = number };

    public static void Configure(EntityTypeBuilder<Bollard> builder) =>
        builder.HasIndex(b => new { b.Pier, b.Number }).IsUnique();
}
