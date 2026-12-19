using System.ComponentModel.DataAnnotations;
using System.Globalization;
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
///     A dolly under a roadster, numbered on two axes: its fields named by their <c>[Display]</c> names, and by the row its key refers
///     to where the key names nothing itself — never by a raw member name.
/// </summary>
[Display(Name = "Kocsi")]
public sealed class Dolly : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Dolly() { }

    public Guid? TenantId { get; private set; }

    public Guid RoadsterId { get; private set; }

    [Display(Name = "Sorszám")]
    public int Serial { get; private set; }

    [Display(Name = "Tengely")]
    public int Axle { get; private set; }

    public static Dolly Under(Roadster roadster, int serial, int axle) => new() { RoadsterId = roadster.Id, Serial = serial, Axle = axle };

    public static void Configure(EntityTypeBuilder<Dolly> builder)
    {
        builder.HasOne<Roadster>().WithMany().HasForeignKey(d => d.RoadsterId);
        builder.HasIndex(d => new { d.TenantId, d.RoadsterId, d.Serial, d.Axle }).IsUnique();
    }
}

/// <summary>A tow bar recorded once by its code and size: the app's own sentence for the index (<c>Refused</c>).</summary>
[Display(Name = "Vonóhorog")]
public sealed class Towbar : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    public const string AlreadyRecorded = "Ez a vonóhorog már rögzítve van.";

    private Towbar() { }

    public Guid? TenantId { get; private set; }

    public string Code { get; private set; } = "";

    public int Size { get; private set; }

    public static Towbar Of(string code, int size) => new() { Code = code, Size = size };

    public static void Configure(EntityTypeBuilder<Towbar> builder) =>
        builder.HasIndex(t => new { t.TenantId, t.Code, t.Size }).IsUnique().Refused(AlreadyRecorded);
}

/// <summary>A winch recorded once by its code and pull: a sentence read in the reader's culture as each refusal is made.</summary>
[Display(Name = "Csörlő")]
public sealed class Winch : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Winch() { }

    public Guid? TenantId { get; private set; }

    public string Code { get; private set; } = "";

    public int Pull { get; private set; }

    public static Winch Of(string code, int pull) => new() { Code = code, Pull = pull };

    public static void Configure(EntityTypeBuilder<Winch> builder) =>
        builder.HasIndex(w => new { w.TenantId, w.Code, w.Pull }).IsUnique().Refused(static () =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "hu" ? "Ez a csörlő már rögzítve van." : "This winch is recorded already.");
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

    [Fact]
    public async Task Fields_are_named_by_their_display_name_and_a_key_by_the_row_it_refers_to()
    {
        await using var database = await StartDatabaseAsync();
        var roadster = Roadster.Of("DLY-001", "MAN");
        await SaveAsync(roadster);
        await SaveAsync(Dolly.Under(roadster, 1, 2));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Dolly.Under(roadster, 1, 2)));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal("A kocsi with this jármű, sorszám, tengely already exists.", failure.Message);
        Assert.Equal(["RoadsterId", "Serial", "Axle"], failure.Fields);
    }

    [Fact]
    public async Task An_index_that_says_its_own_sentence_is_refused_with_it_under_its_fields()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Towbar.Of("TB-50", 50));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Towbar.Of("TB-50", 50)));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(Towbar.AlreadyRecorded, failure.Message);
        Assert.Equal(["Code", "Size"], failure.Fields);
        Assert.IsType<DbUpdateException>(refused.InnerException);
    }

    [Fact]
    public async Task A_sentence_read_as_the_refusal_is_made_follows_the_readers_culture()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Winch.Of("W-5", 5));
        var before = CultureInfo.CurrentUICulture;

        string hungarian;
        string english;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("hu-HU");
            hungarian = Assert.Single((await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Winch.Of("W-5", 5)))).Failures).Message;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            english = Assert.Single((await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Winch.Of("W-5", 5)))).Failures).Message;
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }

        Assert.Equal("Ez a csörlő már rögzítve van.", hungarian);
        Assert.Equal("This winch is recorded already.", english);
    }

    [Fact]
    public void A_blank_sentence_or_none_is_refused_as_the_model_is_built()
    {
        Assert.Throws<ArgumentException>(() => new ModelBuilder().Entity<Towbar>().HasIndex(t => t.Code).Refused(" "));
        Assert.Throws<ArgumentNullException>(() => new ModelBuilder().Entity<Towbar>().HasIndex(t => t.Code).Refused((Func<string>)null!));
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
