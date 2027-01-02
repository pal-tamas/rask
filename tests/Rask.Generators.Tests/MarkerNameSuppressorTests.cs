using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

// RASKSUP005 — the value-object markers (Unique, UniqueWhen, UniqueRefused, Exclusive, ExclusiveWhen) are named without the I prefix on purpose, so "an interface
// starts with I" is suppressed on them, in Rask and in the app, and on nothing else. The .NET analyzers, Sonar and the IDE
// are stood in for by an analyzer that reports the id on every interface declared without the prefix AND on every
// interface without it named in a base list: the suppressor keys on the id and the place, not on who reported it.
public class MarkerNameSuppressorTests
{
    [Theory]
    [InlineData("CA1715")]
    [InlineData("S101")]
    [InlineData("IDE1006")]
    public async Task An_app_value_object_saying_Unique_of_the_tenant_hears_no_prefix_warning(string id)
    {
        var source = """
            using Rask.Values;
            namespace Fleet;
            public sealed class Tenant { }
            public sealed partial record DriverName(string Value) : Text(Value), Unique<Tenant>;
            public sealed partial record Badge(string Value) : Text(Value), Unique;
            public sealed partial record PlateNumber(string Value) : Text(Value), Unique<Tenant, Tenant, Tenant, Tenant>;
            """;

        var (reported, survives) = await RunAsync(source, id);

        Assert.True(reported);
        Assert.False(survives);
    }

    [Fact]
    public async Task An_app_value_object_saying_UniqueWhen_of_its_entity_hears_no_prefix_warning()
    {
        var source = """
            using System;
            using System.Linq.Expressions;
            using Rask.Values;
            namespace Fleet;
            public sealed class Tenant { }
            public sealed class QueuedFile { public bool Waiting { get; set; } }
            public sealed partial record LiveCompany(int Value) : Integer(Value), Unique<Tenant>, UniqueWhen<QueuedFile>
            {
                public static Expression<Func<QueuedFile, bool>> When => f => f.Waiting;
            }
            """;

        var (reported, survives) = await RunAsync(source, "CA1715");

        Assert.True(reported);
        Assert.False(survives);
    }

    [Fact]
    public async Task An_app_value_object_saying_UniqueRefused_hears_no_prefix_warning()
    {
        var source = """
            using Rask.Values;
            namespace Fleet;
            public sealed class Tenant { }
            public sealed partial record VatNumber(string Value) : Text(Value), Unique<Tenant>, UniqueRefused
            {
                public static string Refused => "This VAT number is already recorded.";
            }
            """;

        var (reported, survives) = await RunAsync(source, "CA1715");

        Assert.True(reported);
        Assert.False(survives);
    }

    [Theory]
    [InlineData("CA1715")]
    [InlineData("S101")]
    [InlineData("IDE1006")]
    public async Task An_app_range_saying_Exclusive_of_its_key_hears_no_prefix_warning(string id)
    {
        var source = """
            using System;
            using Rask.Values;
            namespace Fleet;
            public sealed class Tenant { }
            public sealed partial record ChipCode(string Value) : Text(Value);
            public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<ChipCode, Tenant>;
            public sealed partial record Booking(DateTime From, DateTime? To) : Range(From, To), Exclusive;
            public sealed partial record Shift(DateTime From, DateTime? To) : Range(From, To), Exclusive<Tenant, Tenant, Tenant, Tenant>;
            """;

        var (reported, survives) = await RunAsync(source, id);

        Assert.True(reported);
        Assert.False(survives);
    }

    [Fact]
    public async Task An_app_range_saying_ExclusiveWhen_of_its_entity_hears_no_prefix_warning()
    {
        var source = """
            using System;
            using System.Linq.Expressions;
            using Rask.Values;
            namespace Fleet;
            public sealed class Chip { public int? DriverId { get; set; } }
            public sealed partial record ChipCode(string Value) : Text(Value);
            public sealed partial record HeldPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<ChipCode>, ExclusiveWhen<Chip>
            {
                public static Expression<Func<Chip, bool>> When => c => c.DriverId != null;
            }
            """;

        var (reported, survives) = await RunAsync(source, "S101");

        Assert.True(reported);
        Assert.False(survives);
    }

    [Fact]
    public async Task Rasks_own_declarations_of_the_markers_are_spared()
    {
        // Rask.Core's declarations, as written there; the source copy wins over the referenced one (CS0436).
        var source = """
            namespace Rask.Values;
            public interface Unique;
            public interface Unique<T1> : Unique;
            public interface UniqueWhen<TEntity> where TEntity : class;
            public interface Exclusive;
            public interface Exclusive<T1, T2> : Exclusive;
            public interface ExclusiveWhen<TEntity> where TEntity : class;
            """;

        var (reported, survives) = await RunAsync(source, "CA1715");

        Assert.True(reported);
        Assert.False(survives);
    }

    [Theory]
    [InlineData("Unique")]
    [InlineData("UniqueWhen")]
    [InlineData("Exclusive")]
    [InlineData("ExclusiveWhen")]
    [InlineData("Shape")]
    public async Task An_app_interface_without_the_prefix_still_warns_even_under_a_markers_name(string name)
    {
        var source = $$"""
            namespace Fleet;
            public interface {{name}};
            public sealed class Square : {{name}};
            """;

        var (reported, survives) = await RunAsync(source, "CA1715");

        Assert.True(reported);
        Assert.True(survives);
    }

    [Fact]
    public async Task An_unrelated_diagnostic_on_a_marker_is_left_alone()
    {
        var source = """
            using Rask.Values;
            namespace Fleet;
            public sealed class Tenant { }
            public sealed partial record DriverName(string Value) : Text(Value), Unique<Tenant>;
            """;

        var (reported, survives) = await RunAsync(source, "CA9999");

        Assert.True(reported);
        Assert.True(survives);
    }

    [Fact]
    public void The_marker_list_is_one_set_of_names_whatever_the_arity()
    {
        Assert.Equal(
            ["Rask.Values.Exclusive", "Rask.Values.ExclusiveWhen", "Rask.Values.Unique", "Rask.Values.UniqueRefused", "Rask.Values.UniqueWhen"],
            MarkerNameSuppressor.Markers.OrderBy(static n => n, StringComparer.Ordinal));
    }

    private static async Task<(bool Reported, bool Survives)> RunAsync(string source, string id)
    {
        var compilation = CSharpCompilation.Create(
            "Test",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken)],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        // Two-sided, as InlineRulesUnusedSuppressorTests: the rule alone reports it, and the suppressor's run drops it.
        var raw = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new NoPrefix(id)))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        var all = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new NoPrefix(id), new MarkerNameSuppressor()))
            .GetAllDiagnosticsAsync(TestContext.Current.CancellationToken);

        return (raw.Any(d => d.Id == id), all.Any(d => d.Id == id && !d.IsSuppressed));
    }

#pragma warning disable RS1001, RS1017, RS1036, RS1038, RS1041 // a test double standing in for CA1715, Sonar's S101 and the IDE's IDE1006
    private sealed class NoPrefix(string id) : DiagnosticAnalyzer
    {
        private readonly DiagnosticDescriptor _descriptor =
            new(id, "Prefix", "Interface '{0}' should start with I", "Test", DiagnosticSeverity.Warning, true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [_descriptor];

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(
                c =>
                {
                    if (c.Symbol is INamedTypeSymbol { TypeKind: TypeKind.Interface } type && !StartsWithI(type.Name))
                    {
                        c.ReportDiagnostic(Diagnostic.Create(_descriptor, type.Locations[0], type.Name));
                    }
                },
                SymbolKind.NamedType);

            // A base-list entry naming such an interface: where an app's value object says it.
            context.RegisterSyntaxNodeAction(
                c =>
                {
                    var entry = (SimpleBaseTypeSyntax)c.Node;
                    if (c.SemanticModel.GetTypeInfo(entry.Type, c.CancellationToken).Type is INamedTypeSymbol { TypeKind: TypeKind.Interface } type &&
                        !StartsWithI(type.Name))
                    {
                        c.ReportDiagnostic(Diagnostic.Create(_descriptor, entry.Type.GetLocation(), type.Name));
                    }
                },
                SyntaxKind.SimpleBaseType);
        }

        private static bool StartsWithI(string name) => name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]);
    }
#pragma warning restore RS1001, RS1017, RS1036, RS1038, RS1041
}
