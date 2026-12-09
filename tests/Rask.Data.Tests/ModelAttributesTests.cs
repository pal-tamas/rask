using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Rask.Data.Tests.ModelAttributes;

/// <summary>
///     <c>[Default]</c>, <c>[InUse]</c> and <c>[Missing]</c> say what an entity's <c>Configure</c> said — the same schema,
///     the same snapshot annotations, so a model moving to them owes no migration — and a refused delete with no sentence of
///     its own says one made of the [Display] names.
/// </summary>
public sealed class ModelAttributesTests
{
    [Fact]
    public void A_crate_written_in_attributes_migrates_to_the_one_written_in_configure_with_no_operation()
    {
        using var attributed = CrateContext.Attributed();
        using var configured = CrateContext.Configured();

        var operations = configured.GetService<IMigrationsModelDiffer>().GetDifferences(
            attributed.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            configured.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        Assert.Empty(operations);
    }

    [Fact]
    public void The_two_crates_carry_the_same_annotations_into_the_snapshot()
    {
        using var attributed = CrateContext.Attributed();
        using var configured = CrateContext.Configured();

        var fromAttributes = Snapshot(attributed, typeof(AttributedCrate));
        var fromConfigure = Snapshot(configured, typeof(ConfiguredCrate));

        Assert.Equal(fromConfigure, fromAttributes);
        Assert.Contains(fromAttributes, static said => said.Contains(CrateTexts.NoTrolley, StringComparison.Ordinal));
        Assert.Contains(fromAttributes, static said => said.Contains(CrateTexts.InUse, StringComparison.Ordinal));
    }

    [Fact]
    public void A_refused_delete_nothing_worded_says_the_deleted_type_and_the_referring_one()
    {
        using var attributed = CrateContext.Attributed();

        var key = Crate(attributed, typeof(AttributedCrate)).GetForeignKeys().Single();

        Assert.Equal("The kocsi cannot be deleted: a rekesz refers to it.", ReferencedDelete.SentenceFor(key));
    }

    [Fact]
    public void An_in_use_sentence_on_the_class_answers_every_reference_to_it()
    {
        using var attributed = CrateContext.Attributed();

        var crate = Crate(attributed, typeof(AttributedCrate));

        Assert.Equal(CrateTexts.InUse, ReferencedDelete.GeneralSentenceOf(crate));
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
    [InlineData("TachographActivity", "TachographActivities")]
    [InlineData("Obu", "Obus")]
    public void A_class_s_plural_is_its_last_word_s_cased_as_the_class(string @class, string plural)
    {
        var name = new TableName(@class, @class);

        var named = name.Plural;

        Assert.Equal(plural, named);
    }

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
