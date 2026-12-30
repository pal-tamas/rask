using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Rask.Data.Tests.ModelConventions;

/// <summary>
///     A property's initializer is its column's default — the same schema and snapshot as Configure's hand-written SQL, so a
///     model moving to it owes no migration — a refused delete says the two types' [DisplayName]s, and the app-wide naming
///     and delete rules hold every entity.
/// </summary>
public sealed class ModelConventionsTests
{
    [Fact]
    public void A_crate_defaulted_by_its_initializer_migrates_to_the_one_written_in_configure_with_no_operation()
    {
        using var initialized = CrateContext.Initialized();
        using var configured = CrateContext.Configured();

        var operations = configured.GetService<IMigrationsModelDiffer>().GetDifferences(
            initialized.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            configured.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        Assert.Empty(operations);
    }

    [Fact]
    public void The_two_crates_carry_the_same_columns_and_keys_into_the_snapshot()
    {
        using var initialized = CrateContext.Initialized();
        using var configured = CrateContext.Configured();

        var fromInitializer = Snapshot(initialized, typeof(InitializedCrate));
        var fromConfigure = Snapshot(configured, typeof(ConfiguredCrate));

        Assert.Equal(fromConfigure, fromInitializer);
        Assert.Contains("column Slots 12 Never", fromInitializer);
    }

    [Fact]
    public void Two_yards_of_one_value_object_each_default_to_their_own_initializer()
    {
        using var yards = Yards();

        var yard = Crate(yards, typeof(PackageYard)).FindProperty(nameof(PackageYard.Size))!;
        var virtualYard = Crate(yards, typeof(VirtualPackageYard)).FindProperty(nameof(VirtualPackageYard.Size))!;

        Assert.Equal("10000", yard.GetDefaultValueSql());
        Assert.Equal("2000", virtualYard.GetDefaultValueSql());
        Assert.Equal(ValueGenerated.Never, yard.ValueGenerated);
    }

    [Fact]
    public void A_clock_initializer_is_the_database_s_clock_in_UTC()
    {
        using var yards = Yards();

        var yard = Crate(yards, typeof(PackageYard));

        Assert.Equal("strftime('%Y-%m-%d %H:%M:%f', 'now')", yard.FindProperty(nameof(PackageYard.OpenedAt))!.GetDefaultValueSql());
        Assert.Equal("strftime('%Y-%m-%d %H:%M:%f', 'now') || '+00:00'", yard.FindProperty(nameof(PackageYard.CountedAt))!.GetDefaultValueSql());
    }

    [Fact]
    public void A_member_left_at_c_sharp_s_nothing_has_no_default()
    {
        using var yards = Yards();

        var yard = Crate(yards, typeof(PackageYard));

        Assert.Null(yard.FindProperty(nameof(PackageYard.Sealed))!.GetDefaultValueSql());
    }

    [Fact]
    public void A_refused_delete_says_the_deleted_type_and_the_referring_one()
    {
        using var initialized = CrateContext.Initialized();

        var key = Crate(initialized, typeof(InitializedCrate)).GetForeignKeys().Single();

        Assert.Equal("The kocsi cannot be deleted: a rekesz refers to it. Delete or change that rekesz first.", ReferencedDelete.SentenceFor(key));
    }

    [Fact]
    public void One_rule_for_every_other_key_makes_a_belongs_to_restrict_with_no_line_per_entity()
    {
        using var configured = CrateContext.Configured(c => c.DeleteBehavior(others: DeleteBehavior.Restrict));

        var key = Crate(configured, typeof(ConfiguredCrate)).GetForeignKeys().Single();

        Assert.Equal(DeleteBehavior.Restrict, key.DeleteBehavior);
    }

    [Fact]
    public void Without_a_rule_a_belongs_to_refuses_the_delete_as_no_action()
    {
        using var configured = CrateContext.Configured();

        var key = Crate(configured, typeof(ConfiguredCrate)).GetForeignKeys().Single();

        Assert.Equal(DeleteBehavior.NoAction, key.DeleteBehavior);
    }

    [Fact]
    public void Plural_names_each_table_after_its_class_in_the_plural()
    {
        using var trolleys = CrateContext.Trolleys(c => c.TableNames(t => t.Plural));

        var table = trolleys.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Trolley))!.GetTableName();

        Assert.Equal("Trolleys", table);
    }

    [Theory]
    [InlineData("Company", "Companies")]
    [InlineData("DeliveryNote", "DeliveryNotes")]
    [InlineData("Supply", "Supplies")]
    [InlineData("Person", "People")]
    [InlineData("TripActivity", "TripActivities")]
    [InlineData("Obu", "Obus")]
    public void A_class_s_plural_is_its_last_word_s_cased_as_the_class(string @class, string plural)
    {
        var name = new TableName(@class, @class);

        var named = name.Plural;

        Assert.Equal(plural, named);
    }

    // Every entity of this assembly, as an app's context maps it: the value objects too.
    private static NeutralContext Yards() =>
        new(OptionsLayout.LikeAddDbContext<NeutralContext>().UseSqlite("Data Source=:memory:").Options);

    private static IEntityType Crate(DbContext context, Type crate) =>
        context.GetService<IDesignTimeModel>().Model.FindEntityType(crate)!;

    // What a migration's snapshot writes of the crate that Rask reads: its indexes, keys and sentences.
    private static List<string> Snapshot(DbContext context, Type crate)
    {
        var type = Crate(context, crate);
        List<string> said =
        [
            .. type.GetIndexes().Select(i =>
                $"index {string.Join('+', i.Properties.Select(static p => p.Name))}{(i.IsUnique ? " unique" : "")} {Annotations(i)}"),
            .. type.GetForeignKeys().Select(k => $"key {string.Join('+', k.Properties.Select(static p => p.Name))} {k.DeleteBehavior} {Annotations(k)}"),
            .. type.GetProperties().Select(p => $"column {p.Name} {p.GetDefaultValueSql()} {p.ValueGenerated}"),
            $"type {Annotations(type)}",
        ];
        said.Sort(StringComparer.Ordinal);
        return said;
    }

    private static string Annotations(IAnnotatable annotatable) =>
        string.Join(' ', annotatable.GetAnnotations()
            .Where(static a => a.Name.StartsWith("Rask:", StringComparison.Ordinal) && a.Value is string)
            .Select(static a => $"{a.Name}={a.Value}")
            .Order(StringComparer.Ordinal));
}
