using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A tenant-scoped table whose unique indexes say what a collision means — and one that does not.</summary>
public sealed class Lane : Aggregate<int>, IBelongsTo<GuidShop>
{
    public const string NameTaken = "Ilyen néven már létezik viszonylat.";
    public const string CodeTaken = "This code is already in use.";
    public const string RouteTaken = "A lane between these two places already exists.";

    private Lane() { }

    public int? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public string Code { get; private set; } = "";

    public string Origin { get; private set; } = "";

    public string Target { get; private set; } = "";

    public string Slug { get; private set; } = "";

    public static Lane Between(string origin, string target) => new()
    {
        Name = $"{origin}–{target}",
        Code = $"{origin}-{target}".ToUpperInvariant(),
        Origin = origin,
        Target = target,
        Slug = $"{origin}-{target}".ToLowerInvariant(),
    };

    public Lane With(string? name = null, string? code = null, string? slug = null)
    {
        Name = name ?? Name;
        Code = code ?? Code;
        Slug = slug ?? Slug;
        return this;
    }

    public static void Configure(EntityTypeBuilder<Lane> builder)
    {
        // Names the tenant, one column of its own: the message belongs under that field.
        builder.HasIndex(l => new { l.Name, l.TenantId }).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, NameTaken);

        // The tenant first, as a per-tenant index is written: the message still belongs under Code alone.
        builder.HasIndex(l => new { l.TenantId, l.Code }).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, CodeTaken);

        // Two columns of its own: a rule about the row, not about either field.
        builder.HasIndex(l => new { l.TenantId, l.Origin, l.Target }).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, RouteTaken);

        // No message: the provider's error, as it always was.
        builder.HasIndex(l => new { l.TenantId, l.Slug }).IsUnique();
    }

    public new void Delete() => base.Delete();
}

/// <summary>One table for everybody, with one unique column.</summary>
public sealed class Badge : Aggregate<int>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    public const string SerialTaken = "That serial number is already registered.";

    private Badge() { }

    public string Serial { get; private set; } = "";

    public static Badge Numbered(string serial) => new() { Serial = serial };

    public static void Configure(EntityTypeBuilder<Badge> builder) =>
        builder.HasIndex(b => b.Serial).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, SerialTaken);

    public new void Delete() => base.Delete();
}

/// <summary>
/// A unique index that says what its violation means: a save that collides fails the way a validator's rule
/// does — a <see cref="UnprocessableContent" /> carrying the message, under the field the index is over —
/// instead of as the provider's <see cref="DbUpdateException" />.
/// </summary>
public sealed class ViolationMessageTests : IDisposable
{
    private const int Acme = 7;
    private const int Globex = 8;

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_second_row_with_the_same_name_in_one_tenant_fails_with_the_message_under_that_field()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => SaveAsync(Acme, Lane.Between("Gyor", "Graz").With(name: "Budapest–Vienna")));

        Assert.Equal([Lane.NameTaken], refused.Errors["Name"]);
        Assert.Single(refused.Errors);
        Assert.Equal(["Name"], Assert.Single(refused.Failures).Fields);
        Assert.IsType<DbUpdateException>(refused.InnerException);
    }

    [Fact]
    public async Task Another_tenant_can_hold_the_same_name()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        await SaveAsync(Globex, Lane.Between("Budapest", "Vienna"));

        using (TenantInFlight.Across())
        {
            Assert.Equal(2, await Lane.Count(l => l.Name == "Budapest–Vienna", TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task The_message_of_an_index_led_by_the_tenant_lands_under_its_own_field()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => SaveAsync(Acme, Lane.Between("Gyor", "Graz").With(code: "BUDAPEST-VIENNA")));

        Assert.Equal([Lane.CodeTaken], refused.Errors["Code"]);
        Assert.Contains(
            database.Context.Model.FindEntityType(typeof(Lane))!.GetIndexes(),
            i => i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Code"]));
    }

    [Fact]
    public async Task An_index_over_several_columns_fails_once_with_the_message_over_every_one_of_them()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => SaveAsync(Acme, Lane.Between("Budapest", "Vienna").With(name: "other", code: "OTHER", slug: "other")));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(Lane.RouteTaken, failure.Message);
        Assert.Equal(["Origin", "Target"], failure.Fields);
        Assert.Equal("uq_lanes_tenant_id_origin_target", failure.Source);
        Assert.Equal([Lane.RouteTaken], refused.Errors["Origin"]);
        Assert.Equal([Lane.RouteTaken], refused.Errors["Target"]);
    }

    // An index the app declared with no sentence, kept as EF Core's own: the refusal under its field, with the sentence
    // its display names make; the provider's error under it.
    [Fact]
    public async Task An_index_with_no_message_is_refused_under_its_field_with_the_providers_error_kept_inside()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => SaveAsync(Acme, Lane.Between("Gyor", "Graz").With(slug: "budapest-vienna")));

        var failure = Assert.Single(refused.Failures);
        Assert.Contains("Slug", failure.Fields);
        Assert.Contains("UNIQUE", refused.InnerException!.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rename_onto_a_name_that_is_taken_fails_with_the_same_message()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));
        var other = await SaveAsync(Acme, Lane.Between("Gyor", "Graz"));

        UnprocessableContent refused;
        using (TenantInFlight.Use(Acme))
        {
            refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Lane.Update(
                other, l => l.With(name: "Budapest–Vienna"), cancellationToken: TestContext.Current.CancellationToken));
        }

        Assert.Equal([Lane.NameTaken], refused.Errors["Name"]);
    }

    [Fact]
    public async Task A_save_through_plain_ef_core_fails_with_the_message_too()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        UnprocessableContent refused;
        using (TenantInFlight.Use(Acme))
        {
            database.Context.Add(Lane.Between("Gyor", "Graz").With(name: "Budapest–Vienna"));
            refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
                () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        Assert.Equal([Lane.NameTaken], refused.Errors["Name"]);
    }

    [Fact]
    public async Task What_the_caller_is_told_never_holds_the_value_that_collided()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna").With(name: "secret-of-acme"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => SaveAsync(Acme, Lane.Between("Gyor", "Graz").With(name: "secret-of-acme")));

        Assert.DoesNotContain("secret-of-acme", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(refused.Errors.SelectMany(e => e.Value), m => m.Contains("secret-of-acme", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_row_that_collided_is_not_written_and_the_one_it_collided_with_is_untouched()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => SaveAsync(Acme, Lane.Between("Gyor", "Graz").With(name: "Budapest–Vienna")));

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["BUDAPEST-VIENNA"], await Lane.Select(l => l.Code));
        }
    }

    [Fact]
    public async Task A_table_that_is_not_tenant_scoped_reports_its_one_column_the_same_way()
    {
        await using var database = await StartDatabaseAsync();
        await Badge.Numbered("A-1").Save(cancellationToken: TestContext.Current.CancellationToken);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => Badge.Numbered("A-1").Save(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal([Badge.SerialTaken], refused.Errors["Serial"]);
    }

    private static async Task<int> SaveAsync(int tenant, Lane lane)
    {
        using (TenantInFlight.Use(tenant))
        {
            await lane.Save(cancellationToken: TestContext.Current.CancellationToken);
            return lane.Id;
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
