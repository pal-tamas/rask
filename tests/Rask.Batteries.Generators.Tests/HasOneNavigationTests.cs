using System.Globalization;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// A <c>HasOne&lt;X&gt;</c> or <c>BelongsToThrough&lt;X, Via&gt;</c> on the read face: one navigation, read through the path the
/// generator finds — the target's uniquely indexed reference, or the link the second type argument names — and RASK302
/// where there is none, two, or a setter.
/// </summary>
public class HasOneNavigationTests
{
    // An app's shape: a pump's pistol draws from the tank whose TankPistol row names it, one row a pistol.
    private const string Plant = """
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Plant;
        public sealed class Pump : Aggregate<int>
        {
            private Pump() { }
            public HasMany<Pistol> Pistols { get; } = [];
        }
        public sealed class Pistol : Entity<int>
        {
            private Pistol() { }
            public string Serial { get; private set; } = "";
            public BelongsToThrough<Tank, TankPistol> Tank { get; }
        }
        public sealed class Tank : Aggregate<int>
        {
            private Tank() { }
            public string Name { get; private set; } = "";
            public HasMany<TankPistol> Drawn { get; } = [];
        }
        public sealed class TankPistol : Entity<int>
        {
            private TankPistol() { }
            public int PistolId { get; private set; }
            public static void Configure(EntityTypeBuilder<TankPistol> b)
            {
                b.HasOne<Pistol>().WithMany().HasForeignKey(l => l.PistolId);
            }
        }
        """;

    // An app's shape: a file's content, one row a file, naming the file itself.
    private const string Files = """
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Files;
        public sealed class TransactionFile : Aggregate<int>
        {
            private TransactionFile() { }
            public string Name { get; private set; } = "";
            public HasOne<TransactionFileContent> Content { get; }
        }
        public sealed class TransactionFileContent : Aggregate<int>
        {
            private TransactionFileContent() { }
            public byte[]? Bytes { get; private set; }
            public int TransactionFileId { get; private set; }
            public static void Configure(EntityTypeBuilder<TransactionFileContent> b) =>
                b.HasOne<TransactionFile>().WithOne().HasForeignKey<TransactionFileContent>(c => c.TransactionFileId);
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source, new ReadModelGenerator(), "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

    private static string MessageOf(GeneratorRun run) =>
        Assert.Single(run.Diagnostics, d => d.Id == "RASK302").GetMessage(CultureInfo.InvariantCulture);

    [Fact]
    public void A_has_one_through_reads_the_target_the_link_names()
    {
        var run = Run(Plant);

        var pistol = run.GeneratedSource("Plant_PistolRead");

        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK302");
        Assert.Contains(
            "public global::Plant.TankRead? Tank => global::System.Linq.Enumerable.FirstOrDefault(global::System.Linq.Enumerable.Select(TankPistols, link => link.Tank));",
            pistol, StringComparison.Ordinal);
        Assert.Contains("HasOnePaths.Declare<global::Plant.PistolRead, global::Plant.TankRead>(\"Tank\", row => ", pistol, StringComparison.Ordinal);
        Assert.Contains("\"TankPistols.Tank\");", pistol, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_has_one_reads_the_one_row_whose_unique_reference_names_it()
    {
        var run = Run(Files);

        var file = run.GeneratedSource("Files_TransactionFileRead");

        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK302");
        Assert.Contains(
            "public global::Files.TransactionFileContentRead? Content => global::System.Linq.Enumerable.FirstOrDefault(TransactionFileContents);",
            file, StringComparison.Ordinal);
        Assert.Contains("\"TransactionFileContents\");", file, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_unique_index_over_the_reference_alone_makes_it_the_path()
    {
        var run = Run(Files.Replace(
            "b.HasOne<TransactionFile>().WithOne().HasForeignKey<TransactionFileContent>(c => c.TransactionFileId);",
            "b.HasIndex(c => c.TransactionFileId).HasDatabaseName(\"ix\").IsUnique();",
            StringComparison.Ordinal));

        var file = run.GeneratedSource("Files_TransactionFileRead");

        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK302");
        Assert.Contains("FirstOrDefault(TransactionFileContents);", file, StringComparison.Ordinal);
    }

    private const string Quay = """
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Quay;
        public sealed class Lamp : Aggregate<int>
        {
            private Lamp() { }
            public HasOne<Mast> Mast { get; }
        }
        public sealed class Mast : Aggregate<int>
        {
            private Mast() { }
            public BelongsToMany<Lamp> Lamps { get; } = [];
            public static void Configure(EntityTypeBuilder<Mast> b) => b.Reference(m => m.Lamps).ToTable("MastLamp").Unique("On another mast.");
        }
        """;

    [Fact]
    public void A_has_one_reads_the_one_row_whose_unique_list_names_it()
    {
        var run = Run(Quay);

        var lamp = run.GeneratedSource("Quay_LampRead");

        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK302");
        Assert.Contains("public global::Quay.MastRead? Mast => global::System.Linq.Enumerable.FirstOrDefault(Masts);", lamp, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_that_is_not_unique_is_no_path_of_a_has_one_and_says_the_line_to_write()
    {
        var run = Run(Quay.Replace(".Unique(\"On another mast.\")", "", StringComparison.Ordinal));

        Assert.Contains("say b.Reference(x => x.Lamps).Unique() in Mast.Configure", MessageOf(run), StringComparison.Ordinal);
    }

    [Fact]
    public void A_has_one_is_no_column_of_the_face()
    {
        var run = Run(Plant);

        var registry = run.GeneratedSource("__RaskReadModelRegistry");

        Assert.DoesNotContain("ReadColumnMapping(\"Tank\"", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_reference_no_unique_index_covers_is_no_path_of_a_has_one()
    {
        var run = Run(Files.Replace(
            "b.HasOne<TransactionFile>().WithOne().HasForeignKey<TransactionFileContent>(c => c.TransactionFileId);",
            "b.HasOne<TransactionFile>().WithMany().HasForeignKey(c => c.TransactionFileId);",
            StringComparison.Ordinal));

        var message = MessageOf(run);

        Assert.Contains("'TransactionFile.Content' (HasOne<TransactionFileContent>) finds no reference to TransactionFile", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_holding_no_reference_to_the_entity_is_no_path()
    {
        var run = Run(Plant
            .Replace("b.HasOne<Pistol>().WithMany().HasForeignKey(l => l.PistolId);", "", StringComparison.Ordinal)
            .Replace("PistolId", "PistolNumber", StringComparison.Ordinal));

        var message = MessageOf(run);

        Assert.Contains("'Pistol.Tank' (BelongsToThrough<Tank, TankPistol>) finds no path through 'TankPistol'", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_has_one_with_a_setter_is_refused()
    {
        var run = Run(Files.Replace("public HasOne<TransactionFileContent> Content { get; }", "public HasOne<TransactionFileContent> Content { get; private set; }", StringComparison.Ordinal));

        var message = MessageOf(run);

        Assert.Contains("has a setter", message, StringComparison.Ordinal);
    }
}
