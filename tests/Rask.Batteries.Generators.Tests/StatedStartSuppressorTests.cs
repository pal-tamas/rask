using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// RASKSUP006 — `= false` on a stored member says where it starts, which RASK354 asks for, so CA1805 is suppressed there and
// nowhere else. The .NET analyzer is stood in for by one that reports CA1805 on every initializer that is a `false` or a `0`:
// the suppressor keys on the id and the place. The real CA1805 is answered by Rask.Data.Tests, which builds such a member.
public class StatedStartSuppressorTests
{
    private const string Source = """
        using System;
        using Rask.Data;
        namespace Package;

        public sealed class Yard : Aggregate<Guid>
        {
            private int _reads = 0;
            public static bool Shared { get; set; } = false;
            public bool Urgent { get; private set; } = false;
            public int Slots { get; private set; } = 0;
            public HasMany<Valve> Valves { get; } = [];
            public int Reads() => _reads++;
        }

        public sealed class Valve : Entity<Guid>
        {
            public bool Open { get; private set; } = false;
        }

        public sealed class Reading
        {
            public bool Late { get; set; } = false;
        }

        public sealed record YardDraft(string Name)
        {
            public int Slots { get; init; } = 0;
        }
        """;

    [Fact]
    public async Task A_stored_member_of_an_aggregate_or_its_child_may_say_it_starts_at_the_default_and_nothing_else_may()
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Source);

        var all = await compilation
            .WithAnalyzers([new InitializedToDefault(), new StatedStartSuppressor()], new CompilationWithAnalyzersOptions(new AnalyzerOptions([]), null, true, false, reportSuppressedDiagnostics: true))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Open", "Slots", "Urgent"], Members(all.Where(static d => d.IsSuppressed)).Order(StringComparer.Ordinal));
        Assert.Equal(["Late", "Shared", "Slots", "_reads"], Members(all.Where(static d => !d.IsSuppressed)).Order(StringComparer.Ordinal));
    }

    private static IEnumerable<string> Members(IEnumerable<Diagnostic> diagnostics) => diagnostics.Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));

#pragma warning disable RS1001, RS1029, RS1036, RS1038, RS1041, RS2008 // a test double standing in for the .NET analyzers' CA1805, under its id
    private sealed class InitializedToDefault : DiagnosticAnalyzer
    {
        private static readonly DiagnosticDescriptor Rule = new("CA1805", "t", "{0}", "Performance", DiagnosticSeverity.Warning, isEnabledByDefault: true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rule];

        public override void Initialize(AnalysisContext context)
        {
            context.EnableConcurrentExecution();
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.RegisterSyntaxNodeAction(static c =>
            {
                var initializer = (EqualsValueClauseSyntax)c.Node;
                var name = initializer.Parent switch
                {
                    PropertyDeclarationSyntax property => property.Identifier.ValueText,
                    VariableDeclaratorSyntax variable => variable.Identifier.ValueText,
                    _ => null,
                };
                if (name is not null && initializer.Value.ToString() is "false" or "0")
                {
                    c.ReportDiagnostic(Diagnostic.Create(Rule, initializer.GetLocation(), name));
                }
            }, SyntaxKind.EqualsValueClause);
        }
    }
#pragma warning restore RS1001, RS1029, RS1036, RS1038, RS1041, RS2008
}
