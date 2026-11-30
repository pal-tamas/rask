using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK149 quick-fix: an aggregate's or an entity's empty private constructor is deleted.</summary>
public class NeedlessConstructorCodeFixTests
{
    private static readonly string[] Assemblies = ["Rask.Data", "Rask.Cqrs", "Rask.Wire"];

    [Fact]
    public async Task The_fix_deletes_the_first_member_constructor_with_its_comment_and_the_blank_line_after_it()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Chip : Aggregate<Guid>
            {
                private Chip() { } // EF materialization

                public string Name { get; private set; } = "";
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new NeedlessConstructorAnalyzer(), new NeedlessConstructorCodeFixProvider(), "RASK149", source, Assemblies);

        Assert.Equal("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Chip : Aggregate<Guid>
            {
                public string Name { get; private set; } = "";
            }
            """, fixed_);
    }

    [Fact]
    public async Task The_fix_between_members_keeps_one_blank_line()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Chip : Aggregate<Guid>
            {
                public string Name { get; private set; } = "";

                private Chip() { }

                public static Chip For(string name) => new() { Name = name };
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new NeedlessConstructorAnalyzer(), new NeedlessConstructorCodeFixProvider(), "RASK149", source, Assemblies);

        Assert.Contains("""
                public string Name { get; private set; } = "";

                public static Chip For
            """, fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_deletes_every_needless_constructor_of_the_document()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                private Order() { }

                public HasMany<OrderLine> Lines { get; } = new();
            }
            public sealed class OrderLine : Entity<Guid>
            {
                private OrderLine() { }

                public int Quantity { get; private set; }
            }
            public sealed class Address
            {
                private Address() { }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new NeedlessConstructorAnalyzer(), new NeedlessConstructorCodeFixProvider(), "RASK149", source, Assemblies);

        Assert.DoesNotContain("private Order()", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("private OrderLine()", fixed_, StringComparison.Ordinal);
        Assert.Contains("private Address() { }", fixed_, StringComparison.Ordinal);
    }
}
