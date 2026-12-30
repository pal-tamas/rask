using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK166: a <c>{ get; private set; }</c> nothing in the type assigns but its constructors, and its Fix all.</summary>
public class UnassignedSetterTests
{
    private const string Source = """
        using System;
        using Rask.Data;
        namespace Package;
        public sealed class Station : Aggregate<Guid>
        {
            public string Name { get; private set; } = "";
            public int Stands { get; private set; }
            public string Code { get; private set; } = "";
            public int Visits { get; private set; }
            public bool Closed { get; private set; }
            public string Owner { get; private set; } = "";
            public string Note { get; private set; } = "";
            public string Kept { get; set; } = "";
            public void Close() => Closed = true;
            public void Visit() => Visits++;
            public void Rename(string name) => (Code, _) = (name, 1);
            public static Station Open(string owner) => new() { Owner = owner };
        }
        public sealed partial class Stand : Entity<int>
        {
            private Stand() { }
            public Stand(string grade, Stand other) { Grade = grade; this.Rail = grade; other.Spare = grade; Action a = () => Late = grade; }
            public string Grade { get; private set; } = "";
            public string Rail { get; private set; } = "";
            public string Spare { get; private set; } = "";
            public string Late { get; private set; } = "";
        }
        public sealed partial class Stand
        {
            public void Swap() => Grade = Rail;
        }
        public sealed class Plain
        {
            public string Name { get; private set; } = "";
        }
        """;

    [Fact]
    public async Task A_private_setter_only_the_constructors_use_is_RASK166_and_one_a_step_uses_is_not()
    {
        var found = await CodeFixHarness.AnalyzerDiagnosticsAsync(new UnassignedSetterAnalyzer(), Source, "Rask.Data");

        Assert.Equal(
            ["'Station.Name'", "'Station.Stands'", "'Station.Note'", "'Stand.Rail'"],
            found.Where(static d => d.Id == "RASK166").OrderBy(static d => d.Location.SourceSpan.Start).Select(static d => d.GetMessage().Split(' ')[0]));
        Assert.All(found, static d => Assert.Equal(DiagnosticSeverity.Info, d.Severity));
    }

    // Every partial aggregate has a nested type: the request the generator writes for its Create.
    [Fact]
    public async Task A_nested_type_keeps_the_setters_it_uses_and_no_others()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Stock;
            public sealed partial class Shelf : Aggregate<Guid>
            {
                public string Name { get; private set; } = "";
                public string Aisle { get; private set; } = "";
                public string Label { get; private set; } = "";
                public sealed class Mover { public void Move(Shelf shelf, string aisle) => shelf.Aisle = aisle; }
            }
            partial class Shelf
            {
                [System.CodeDom.Compiler.GeneratedCode("Rask.Operations", "1")]
                public sealed class CreateRequest { public string? Name { get; set; } internal void Write(Shelf shelf) => shelf.Label = Name!; }
            }
            """;

        var found = await CodeFixHarness.AnalyzerDiagnosticsAsync(new UnassignedSetterAnalyzer(), source, "Rask.Data");

        Assert.Equal(["'Shelf.Name'"], found.Where(static d => d.Id == "RASK166").Select(static d => d.GetMessage().Split(' ')[0]));
    }

    [Fact]
    public async Task The_RASK166_fix_all_declares_every_one_get_only_and_leaves_the_rest()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new UnassignedSetterAnalyzer(), new GetOnlyPropertyCodeFixProvider(), "RASK166", Source, "Rask.Data");

        Assert.Contains("public string Name { get; } = \"\";", fixed_, StringComparison.Ordinal);
        Assert.Contains("public int Stands { get; }\n", fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("public string Note { get; } = \"\";", fixed_, StringComparison.Ordinal);
        Assert.Contains("public string Rail { get; } = \"\";", fixed_, StringComparison.Ordinal);
        Assert.Contains("public bool Closed { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public string Owner { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public string Spare { get; private set; }", fixed_, StringComparison.Ordinal);
    }
}
