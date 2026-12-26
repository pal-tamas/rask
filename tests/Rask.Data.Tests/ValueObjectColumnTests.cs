using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

/// <summary>A one-value value object the usual way: a text declared from its base record, with a rule of its own.</summary>
public sealed partial record ContactName(string Value) : Text(Value)
{
    public const string TooShort = "A name has at least two characters.";

    // The rule, where the value is: asked as it is made, and by every form and write over the model. A blank
    // name is the base's to refuse, as required.
    protected override IEnumerable<Problem> Rules()
    {
        if (Value.Length is > 0 and < 2)
        {
            yield return Problem.Whole(TooShort);
        }
    }
}

/// <summary>The shape RASK084 asks for: nothing public to set, built through a private constructor.</summary>
public sealed record ContactCode
{
    private ContactCode() { }

    public string Value { get; private set; } = "";

    public static ContactCode Of(string value) => new() { Value = value };
}

/// <summary>A one-value value object that is a struct, with no rule of its own.</summary>
public readonly record struct ContactRank(int Value);

/// <summary>An adopted table whose name is a value object — and is what the unique rule is over.</summary>
public sealed partial class Contact : Aggregate<int>, IBelongsTo<GuidShop>
{
    public const string NameTaken = "Ilyen néven már van névjegy.";
    public const string CodeTaken = "This code is already in use.";

    private Contact() { }

    public int? TenantId { get; private set; }

    public ContactName Name { get; private set; }

    public ContactCode? Code { get; private set; }

    public ContactRank Rank { get; private set; }

    public void Update(UpdateRequest r) => base.Update(r);

    public static Contact Named(string name, string? code = null, int rank = 0) =>
        new() { Name = ContactName.Create(name), Code = code is null ? null : ContactCode.Of(code), Rank = new ContactRank(rank) };

    public void Rename(string name) => Name = ContactName.Create(name);

    public static void Configure(EntityTypeBuilder<Contact> builder)
    {
        builder.ToTable("Contacts");
#pragma warning disable RASK169 // compared column for column with the hand-mapped complex shape below, which says 255 in Configure too
        builder.Property(c => c.Name).IsRequired().HasMaxLength(255);
#pragma warning restore RASK169
        builder.HasIndex(c => new { c.Name, c.TenantId }).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, NameTaken);
        builder.HasIndex(c => c.Code).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, CodeTaken);
    }

    public new void Delete() => base.Delete();
}

/// <summary>The same table as a one-value value object used to be mapped, for the columns to be compared with.</summary>
public sealed class ComplexContact
{
    public int Id { get; set; }

    public int? TenantId { get; set; }

    public ContactName Name { get; set; } = ContactName.Create("--");

    public ContactCode? Code { get; set; }

    public ContactRank Rank { get; set; }

    // Every aggregate carries its Version: the table had it before the value objects moved too.
    public int Version { get; set; }
}

public sealed class ComplexContactContext(DbContextOptions<ComplexContactContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<ComplexContact>(e =>
        {
            e.ToTable("Contacts");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.TenantId).HasColumnName("tenant_id");
            e.ComplexProperty(x => x.Name, b => b.Property(v => v.Value).HasColumnName("name").HasMaxLength(255));
            e.ComplexProperty(x => x.Code, b => b.Property(v => v.Value).HasColumnName("code"));
            e.ComplexProperty(x => x.Rank, b => b.Property(v => v.Value).HasColumnName("rank"));
            e.Property(x => x.Version).HasColumnName("version");
        });
}

/// <summary>
/// A value object that holds one value is stored as that value's column — a converted scalar — so it can be
/// indexed and made unique like any other column, and the table is the one the old complex mapping produced.
/// </summary>
public sealed class ValueObjectColumnTests : IDisposable
{
    private const int Acme = 7;
    private const int Globex = 8;

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task The_value_object_is_one_scalar_column_named_after_the_property_with_its_own_facets()
    {
        await using var database = await StartDatabaseAsync();

        var name = database.Context.Model.FindEntityType(typeof(Contact))!.FindProperty(nameof(Contact.Name))!;

        Assert.Equal("name", name.GetColumnName());
        Assert.Equal(typeof(string), name.GetValueConverter()!.ProviderClrType);
        Assert.Equal(255, name.GetMaxLength());
        Assert.False(name.IsNullable);
    }

    [Fact]
    public async Task The_table_has_the_columns_the_complex_mapping_gave_it()
    {
        await using var database = await StartDatabaseAsync();
        using var complex = new ComplexContactContext(OptionsLayout.LikeAddDbContext<ComplexContactContext>().UseSqlite("Data Source=:memory:").Options);

        var now = ColumnsOf(database.Context);
        var before = ColumnsOf(complex);

        Assert.Equal(before, now);
    }

    [Fact]
    public async Task Every_shape_of_one_value_type_is_saved_and_read_back_whole()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, Contact.Named("Ada", code: "A-1", rank: 3));
        var bare = await SaveAsync(Acme, Contact.Named("Bob"));

        Contact ada, bob;
        using (TenantInFlight.Use(Acme))
        {
            ada = (await Contact.Find(id, cancellationToken: TestContext.Current.CancellationToken))!;
            bob = (await Contact.Find(bare, cancellationToken: TestContext.Current.CancellationToken))!;
        }

        Assert.Equal(ContactName.Create("Ada"), ada.Name);
        Assert.Equal("A-1", ada.Code!.Value);
        Assert.Equal(new ContactRank(3), ada.Rank);
        Assert.Null(bob.Code);
    }

    [Fact]
    public async Task An_index_over_the_value_objects_column_builds_and_keeps_two_tenants_apart()
    {
        await using var database = await StartDatabaseAsync();
        var index = database.Context.Model.FindEntityType(typeof(Contact))!.GetIndexes()
            .Single(i => i.Properties.Select(p => p.Name).SequenceEqual(["Name", "TenantId"]));
        await SaveAsync(Acme, Contact.Named("Ada"));

        await SaveAsync(Globex, Contact.Named("Ada"));

        Assert.True(index.IsUnique);
        using (TenantInFlight.Across())
        {
            Assert.Equal(2, await Contact.Count(cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_duplicate_is_refused_with_the_message_under_the_property_not_under_its_inner_value()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Contact.Named("Ada"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Acme, Contact.Named("Ada")));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(Contact.NameTaken, failure.Message);
        Assert.Equal(["Name"], failure.Fields);
        Assert.IsType<DbUpdateException>(refused.InnerException);
    }

    [Fact]
    public async Task A_nullable_value_object_collides_only_when_it_has_a_value()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Contact.Named("Ada"));
        await SaveAsync(Acme, Contact.Named("Bob"));
        await SaveAsync(Acme, Contact.Named("Cy", code: "C-1"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Acme, Contact.Named("Di", code: "C-1")));

        Assert.Equal(["Code"], Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public async Task The_read_face_filters_and_sorts_by_the_value_object_and_the_value_it_holds()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Contact.Named("Adam", rank: 2));
        await SaveAsync(Acme, Contact.Named("Ada", rank: 9));
        await SaveAsync(Acme, Contact.Named("Bob", rank: 5));

        List<ContactName> names;
        using (TenantInFlight.Use(Acme))
        {
            names = await Contact.Where(c => c.Name.Value.StartsWith("Ada") && c.Rank.Value > 1).OrderBy(c => c.Name).Select(c => c.Name);
        }

        Assert.Equal(["Ada", "Adam"], names.Select(n => n.Value));
    }

    [Fact]
    public async Task On_the_write_model_the_whole_value_and_the_value_inside_it_both_compare_in_sql()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, Contact.Named("Ada"));
        var wanted = ContactName.Create("Ada");

        using (TenantInFlight.Use(Acme))
        {
            var whole = await database.Context.Set<Contact>().AsNoTracking()
                .Where(c => c.Name == wanted).ToListAsync(TestContext.Current.CancellationToken);
            var inside = await database.Context.Set<Contact>().AsNoTracking()
                .Where(c => c.Name.Value.Contains("d")).ToListAsync(TestContext.Current.CancellationToken);

            Assert.Single(whole);
            Assert.Single(inside);
        }
    }

    [Fact]
    public async Task The_generated_update_writes_the_value_and_so_does_a_rename()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, Contact.Named("Ada"));

        using (TenantInFlight.Use(Acme))
        {
            await Contact.Update(id, name: ContactName.Create("Adele"), rank: new ContactRank(0), cancellationToken: TestContext.Current.CancellationToken);
            var updated = await Contact.Select(c => c.Name);
            await Contact.Update(id, c => c.Rename("Adeline"), cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal([ContactName.Create("Adele")], updated);
            Assert.Equal([ContactName.Create("Adeline")], await Contact.Select(c => c.Name));
        }
    }

    private static List<string> ColumnsOf(DbContext context) =>
        [.. context.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables
            .Single(t => t.Name == "Contacts").Columns
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => $"{c.Name} {c.StoreType} {(c.IsNullable ? "NULL" : "NOT NULL")}")];

    private static async Task<int> SaveAsync(int tenant, Contact contact)
    {
        using (TenantInFlight.Use(tenant))
        {
            await contact.Save(cancellationToken: TestContext.Current.CancellationToken);
            return contact.Id;
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
