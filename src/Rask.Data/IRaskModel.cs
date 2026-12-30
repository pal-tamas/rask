using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     How the classes become tables. Rask names and maps them by itself; say in <c>Configure</c> what one table needs beyond that, and
///     here what holds for all of them.
/// </summary>
/// <remarks>
///     <para><b>What needs no line</b></para>
///     <para>
///         <c>DeliveryNote</c> is the table <c>delivery_notes</c>, <c>PostedOn</c> the column <c>posted_on</c>. A value object brings its
///         length and scale, a reference its foreign key and index, a property's initializer the column's default, <c>Unique</c> on a
///         value object the unique index. The same model runs on SQLite, PostgreSQL and SQL Server.
///     </para>
///     <para><b>What a table says for itself</b></para>
///     <list type="table">
///         <listheader><term>In <c>Configure</c></term><description>It gives</description></listheader>
///         <item><term><c>b.HasIndex(p => p.Name).Covering(p => p.Stock)</c></term><description>an index that answers a list without reading the table</description></item>
///         <item><term><c>b.HasIndex(p => new { p.Row, p.Shelf }).IsUnique().Refused("…")</c></term><description>no two alike, with your sentence in the form</description></item>
///         <item><term><c>b.HasIndex(…).Where(p => p.Active)</c></term><description>an index over some rows only</description></item>
///         <item><term><c>b.Computed(p => p.Worth, p => p.Pieces * p.Weight)</c></term><description>a column the database works out and a query can sort by</description></item>
///         <item><term><c>b.Numbered(n => n.Place, within: n => n.Year, by: n => n.PostedOn)</c></term><description>1, 2, 3 … within each year, kept through every save</description></item>
///         <item><term><c>b.LockedBy(l => l.Period, (Period p) => p.Closed, "…")</c></term><description>a row nobody writes while the other is closed</description></item>
///         <item><term><c>b.ToTable("Products")</c>, <c>HasColumnName</c></term><description>the name a table has already</description></item>
///     </list>
///     <para>Everything else of EF Core's <c>EntityTypeBuilder</c> works there as well.</para>
///     <para><b>Text</b></para>
///     <para>
///         Text is compared and sorted in the app's language, with case aside: "ada" finds "Ada" on every database. To set accents
///         aside too, write <c>p.Name.Loosely().Contains(typed)</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Writing SQL for one database into the model, as <c>HasFilter("…")</c> or <c>HasDefaultValueSql("…")</c>. The other databases, the
///         tests' among them, read it differently. The C# forms above are written for whichever it is.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.EntityFrameworkCore;
/// using Microsoft.EntityFrameworkCore.Metadata.Builders;
///
/// public sealed partial record Sku(string Value) : Text(Value, MaxLength: 20), Unique;
///
/// public sealed partial class Product : Aggregate<ProductId>
/// {
///     public Sku Sku { get; private set; }
///     public int Row { get; private set; }
///     public int Shelf { get; private set; }
///     public int Pieces { get; private set; }
///     public bool Active { get; private set; } = true;
///
///     public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
///
///     public static void Configure(EntityTypeBuilder<Product> b)
///     {
///         b.HasIndex(p => p.Active).Covering(p => p.Pieces);
///         b.HasIndex(p => new { p.Row, p.Shelf }).IsUnique().Refused("Something stands on that shelf already.");
///     }
/// }
///
/// public sealed class ShopModel : IRaskModel
/// {
///     public static void Conventions(ModelConfigurationBuilder c) => c.Properties<string>().HaveMaxLength(1000);
///
///     public static void Model(ModelBuilder m) => m.HasDefaultSchema("shop");
/// }
///     ]]></code>
/// </example>
/// <page address="tables" title="Tables, indexes and names" group="Data" order="15" steps="none" search="Mapping C# classes to tables with EF Core, in C# only" />
public interface IRaskModel
{
    /// <summary>
    ///     The conventions every property and relationship is mapped under — EF Core's
    ///     <c>ConfigureConventions</c>, for the whole app.
    /// </summary>
    /// <param name="configurationBuilder">The conventions being configured.</param>
    /// <remarks>
    ///     An app has one <c>IRaskModel</c>: a second class in the project is RASK110, and a second one from another assembly
    ///     stops the start, naming both. Its rules reach every model Rask builds — the app's context, the batteries' tables and
    ///     the read faces' — so a length set here for every string never cuts a battery's own text columns, which state theirs.
    /// </remarks>
    static virtual void Conventions(ModelConfigurationBuilder configurationBuilder)
    {
    }

    /// <summary>
    ///     What the model as a whole carries — a default schema, a sequence. Runs after Rask's conventions and
    ///     before each entity's own <c>Configure</c>.
    /// </summary>
    /// <param name="modelBuilder">The model being built.</param>
    static virtual void Model(ModelBuilder modelBuilder)
    {
    }
}
