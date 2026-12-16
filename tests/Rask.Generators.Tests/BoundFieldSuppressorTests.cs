using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

// RASKSUP006 — a plain form's field (`decimal Amount;` bound by `.Bind(() => Amount)`) is written by its control, so the
// compiler's "never assigned" (CS0649) is suppressed on it, and on no field nothing binds.
public class BoundFieldSuppressorTests
{
    [Fact]
    public async Task A_field_a_control_binds_hears_no_never_assigned_warning()
    {
        var source = """
            using System;
            using System.Linq.Expressions;
            namespace Shop;
            public sealed class Control { public Control Bind<T>(Expression<Func<T>> bound) => this; }
            public sealed class ChargeForm
            {
                private decimal Amount;
                public Control Render(Control c) => c.Bind(() => Amount);
                public decimal Sent() => Amount;
            }
            """;

        var (reported, survives) = await RunAsync(source);

        Assert.True(reported);
        Assert.False(survives);
    }

    [Fact]
    public async Task A_field_nothing_binds_still_hears_it()
    {
        var source = """
            namespace Shop;
            public sealed class ChargeForm
            {
                private decimal Amount;
                public decimal Sent() => Amount;
            }
            """;

        var (reported, survives) = await RunAsync(source);

        Assert.True(reported);
        Assert.True(survives);
    }

    [Fact]
    public async Task A_bind_of_another_types_field_of_the_same_name_spares_nothing()
    {
        var source = """
            using System;
            using System.Linq.Expressions;
            namespace Shop;
            public sealed class Control { public Control Bind<T>(Expression<Func<T>> bound) => this; }
            public sealed class Other { public decimal Amount { get; set; } }
            public sealed class ChargeForm
            {
                private decimal Amount;
                private readonly Other _other = new();
                public Control Render(Control c) => c.Bind(() => _other.Amount);
                public decimal Sent() => Amount;
            }
            """;

        var (reported, survives) = await RunAsync(source);

        Assert.True(reported);
        Assert.True(survives);
    }

    private static async Task<(bool Reported, bool Survives)> RunAsync(string source)
    {
        var compilation = CSharpCompilation.Create(
            "Test",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken)],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var raw = compilation.GetDiagnostics(TestContext.Current.CancellationToken);
        var all = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new BoundFieldSuppressor()))
            .GetAllDiagnosticsAsync(TestContext.Current.CancellationToken);

        return (raw.Any(d => d.Id == "CS0649"), all.Any(d => d.Id == "CS0649" && !d.IsSuppressed));
    }
}
