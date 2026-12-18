using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A vehicle whose plate and name together are one vehicle's: an index no unique value says (RASK325 leaves it).</summary>
[Display(Name = "Jármű")]
public sealed class Roadster : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Roadster() { }

    public Guid? TenantId { get; private set; }

    [Display(Name = "Rendszám")]
    public string Plate { get; private set; } = "";

    [Display(Name = "Név")]
    public string Name { get; private set; } = "";

    public static Roadster Of(string plate, string name) => new() { Plate = plate, Name = name };

    public static void Configure(EntityTypeBuilder<Roadster> builder) =>
        builder.HasIndex(l => new { l.TenantId, l.Plate, l.Name }).IsUnique();
}

/// <summary>A trailer hitched to one roadster at most: a one-to-one reference, kept as EF Core's unique index.</summary>
[Display(Name = "Pótkocsi")]
public sealed class Semitrailer : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Semitrailer() { }

    public Guid? TenantId { get; private set; }

    public Guid RoadsterId { get; private set; }

    public static Semitrailer On(Roadster roadster) => new() { RoadsterId = roadster.Id };

    public static void Configure(EntityTypeBuilder<Semitrailer> builder)
    {
        builder.HasOne<Roadster>().WithMany().HasForeignKey(t => t.RoadsterId);
        builder.HasIndex(t => t.RoadsterId).IsUnique();
    }
}

/// <summary>
///     A unique index kept as EF Core's own — several values of the row, a one-to-one reference — refuses a save the way a
///     unique value does (TA, 2026-12-18: it surfaced as a raw <see cref="DbUpdateException" />): under its fields, with
///     a sentence made of their display names and the row's.
/// </summary>
public sealed class EfUniqueIndexRefusalTests : IDisposable
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e12");

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Two_rows_of_one_plate_and_name_are_refused_under_both_fields_naming_them()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Roadster.Of("ABC-123", "Volvo"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Roadster.Of("ABC-123", "Volvo")));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal("A jármű with this rendszám, név already exists.", failure.Message);
        Assert.Equal(["Plate", "Name"], failure.Fields);
        Assert.IsType<DbUpdateException>(refused.InnerException);
    }

    [Fact]
    public async Task A_second_trailer_on_one_roadster_is_refused_as_taken_by_another()
    {
        await using var database = await StartDatabaseAsync();
        var roadster = Roadster.Of("XYZ-987", "Scania");
        await SaveAsync(roadster);
        await SaveAsync(Semitrailer.On(roadster));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Semitrailer.On(roadster)));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal("The jármű already belongs to another pótkocsi.", failure.Message);
        Assert.Equal(["RoadsterId"], failure.Fields);
    }

    private static async Task SaveAsync<T>(T row)
        where T : Aggregate<Guid>
    {
        using (TenantInFlight.Use(Acme))
        {
            await row.Save(cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
