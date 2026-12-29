using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK107 — an aggregate or a child entity is made with <c>new</c> outside the type that guards it.
/// </summary>
/// <remarks>
///     <para>
///         An aggregate keeps its invariants by being made in one place: its own factory, or the generated
///         <c>X.Create(…)</c>. A private parameterless constructor used to say so; this says it instead, so the
///         constructor need not be written. A child is made by its own type or by the entity that holds it.
///     </para>
///     <para>
///         Generated code is not analyzed: the generated writes start from <c>new X()</c> on purpose. EF Core builds
///         a row through reflection, not through <c>new</c>, so it never meets this rule.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EntityCreationAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK107: An entity is created outside the type that guards it.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///
    /// var product = new Product();   // RASK107
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///
    /// var product = await Product.Create(ProductName.Create("Anvil"));
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask107 = new(
        "RASK107",
        "An entity is created outside the type that guards it",
        "'{0}' is {1}, so it is made only {2} — make it through {3} instead of 'new'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An aggregate keeps its invariants by being made in one place: a member of its own type (a "
                     + "static factory) or the generated Create. A child entity is made by its own type or by the "
                     + "entity that holds it. EF Core builds rows through reflection and is not affected.",
        helpLinkUri: DiagnosticHelp.Link("RASK107"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask107);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(Analyze, OperationKind.ObjectCreation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (creation.Type is not INamedTypeSymbol created || !AggregateShape.IsMappedEntity(created))
        {
            return;
        }

        var aggregate = AggregateShape.IsAggregate(created);
        for (var container = context.ContainingSymbol.ContainingType; container is not null; container = container.ContainingType)
        {
            if (SymbolEqualityComparer.Default.Equals(container, created) || (!aggregate && Holds(container, created)))
            {
                return;
            }
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask107,
            creation.Syntax.GetLocation(),
            created.Name,
            aggregate ? "an aggregate" : "a child entity",
            aggregate ? "inside '" + created.Name + "'" : "inside '" + created.Name + "' or the entity that holds it",
            Through(created, context.ContainingSymbol, context.Compilation)));
    }

    // The way in the message names: the factories the call site can reach — "'Chip.For(…)' or 'Chip.Create(…)'" —
    // or, with none, the place one belongs.
    private static string Through(INamedTypeSymbol created, ISymbol caller, Compilation compilation)
    {
        var within = caller.ContainingType ?? (ISymbol)caller.ContainingAssembly;
        var factories = created.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(m => IsFactory(created, m) && compilation.IsSymbolAccessibleWithin(m, within))
            .Select(static m => "'" + m.ContainingType.Name + "." + m.Name + "(…)'")
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static n => n, StringComparer.Ordinal)
            .ToList();

        return factories.Count switch
        {
            0 => "a static factory on '" + created.Name + "'",
            1 => factories[0],
            _ => string.Join(", ", factories.Take(factories.Count - 1)) + " or " + factories[factories.Count - 1],
        };
    }

    // A static method of the type that hands it back — itself, or a Task or ValueTask of it — its factory.
    private static bool IsFactory(INamedTypeSymbol created, IMethodSymbol method) =>
        method is { IsStatic: true, MethodKind: MethodKind.Ordinary, IsGenericMethod: false } &&
        (SymbolEqualityComparer.Default.Equals(method.ReturnType, created) ||
         (method.ReturnType is INamedTypeSymbol { Name: "Task" or "ValueTask", TypeArguments.Length: 1 } task &&
          string.Equals(task.ContainingNamespace?.ToDisplayString(), "System.Threading.Tasks", StringComparison.Ordinal) &&
          SymbolEqualityComparer.Default.Equals(task.TypeArguments[0], created)));

    // Whether the entity holds the child as a collection or a single child of its own.
    private static bool Holds(INamedTypeSymbol holder, INamedTypeSymbol child) =>
        AggregateShape.IsEntity(holder) &&
        holder.GetMembers().OfType<IPropertySymbol>().Any(p =>
            GeneratedModelShape.DescribeChild(holder, p) is { } held &&
            SymbolEqualityComparer.Default.Equals(held.ChildType, child));
}
