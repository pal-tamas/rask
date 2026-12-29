using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK322 — a static method declared on aggregate <c>A</c> writes another aggregate <c>B</c>: a call of <c>B</c>'s
///     factory or generated entry (<c>B.Create</c>, <c>B.Update</c>, <c>B.Delete</c>, <c>B.Rematch(id)</c>), of an
///     operation on a <c>B</c> it holds (<c>b.Rematch()</c>, <c>b.Save()</c>, <c>b.Delete()</c>), or a <c>ForEach</c> over
///     <c>B</c>s. An error.
/// </summary>
/// <remarks>
///     Bulk work lives as a static method of the aggregate it changes — <c>Fueling.RematchFor(code, from) =&gt;
///     Where(…).ForEach(f =&gt; f.Rematch())</c> — so such a method writes only its own type. Reading <c>B</c>
///     (<c>Where</c>, <c>Find</c>, <c>Count</c>) and raising or publishing an event are not writes, and are not reported.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StaticWriteAcrossAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK322";

    // B's writes that are no method B declares itself: its generated and Rask.Data entries.
    private static readonly ImmutableHashSet<string> Writes = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Create", "Update", "Delete", "Save", "UpdateWhere", "DeleteWhere", "Import", "FindOrCreate");

    /// <summary>A static method of one aggregate writes another: A {0} static method writes only {1}; change a {2} through its own method or an event.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public int Stock { get; private set; }
    ///
    ///     public void Remove(int units) => Stock -= units;
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public static async Task Reserve(ProductId product, int units)
    ///     {
    ///         var found = await Product.Find(product);
    ///         found!.Remove(units);   // RASK322
    ///         await found.Save();   // RASK322
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public int Stock { get; private set; }
    ///
    ///     public void Remove(int units) => Stock -= units;
    ///
    ///     public static async Task Reserve(ProductId product, int units)
    ///     {
    ///         var found = await Find(product);
    ///         found!.Remove(units);
    ///         await found.Save();
    ///     }
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId> { }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A static method of one aggregate writes another",
        "A {0} static method writes only {1}; change a {2} through its own method or an event",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Bulk work lives as a static method of the aggregate it changes, so it writes that type alone: "
                     + "Fueling.RematchFor(code, from) => Where(…).ForEach(f => f.Rematch()). Another aggregate changes "
                     + "through its own method — a static method of its own — or from an event its handler hears. "
                     + "Reading another aggregate, and raising an event, are fine.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.Aggregate`1") is null)
            {
                return;
            }

            start.RegisterOperationAction(Analyze, OperationKind.Invocation);
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        if (StaticOwner(context.ContainingSymbol) is not { } owner)
        {
            return;
        }

        var call = (IInvocationOperation)context.Operation;
        if (Written(call, context.CancellationToken) is { } written && !SymbolEqualityComparer.Default.Equals(written.OriginalDefinition, owner.OriginalDefinition))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule, call.Syntax.GetLocation(), owner.Name, Plural(owner.Name), written.Name));
        }
    }

    // The aggregate whose static method this is — through any lambda or local function inside it — or null.
    private static INamedTypeSymbol? StaticOwner(ISymbol? symbol)
    {
        while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction } inner)
        {
            symbol = inner.ContainingSymbol;
        }

        return symbol is IMethodSymbol { IsStatic: true, ContainingType: { } type } && AggregateShape.IsAggregate(type)
            ? type
            : null;
    }

    // The aggregate the call writes, or null for a read, an event, or a call that is no aggregate's.
    private static INamedTypeSymbol? Written(IInvocationOperation call, CancellationToken cancellationToken)
    {
        var method = call.TargetMethod.ReducedFrom ?? call.TargetMethod;
        var name = method.Name;

        // `….ForEach(f => …)` over aggregates: the work it does to each is a write.
        if (name is "ForEach")
        {
            return ElementOf(ConfigureCalls.Receiver(call)?.Type);
        }

        // B.Create(…), B.Delete(id), B.Rematch(id), B.Import(…): a static called on B — its factory, the entry of one of
        // its operations, or one of Rask.Data's writes declared for every aggregate.
        if (method.IsStatic && !method.IsExtensionMethod)
        {
            return Qualifier(call, cancellationToken) is { } type && AggregateShape.IsAggregate(type) &&
                   (Writes.Contains(name) || IsOperation(type, name))
                ? type
                : null;
        }

        // b.Rematch(), b.Save(), b.Delete(): an operation on a B it holds (an extension's receiver included).
        var receiver = ConfigureCalls.Unwrapped(ConfigureCalls.Receiver(call))?.Type as INamedTypeSymbol;
        return receiver is not null && AggregateShape.IsAggregate(receiver) &&
               (Writes.Contains(name) || IsOperation(receiver, name))
            ? receiver
            : null;
    }

    // The type a static call is made on: `B` of `B.Create(…)`, the method's own type when it is called unqualified.
    private static INamedTypeSymbol? Qualifier(IInvocationOperation call, CancellationToken cancellationToken) =>
        call.Syntax is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } &&
        call.SemanticModel?.GetSymbolInfo(access.Expression, cancellationToken).Symbol is INamedTypeSymbol named
            ? named
            : call.TargetMethod.ContainingType;

    // A public instance method B declares in source that changes it: one returning nothing, a Task, or B.
    private static bool IsOperation(INamedTypeSymbol type, string name) =>
        type.GetMembers(name).OfType<IMethodSymbol>().Any(m =>
            m is { IsStatic: false, MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public } &&
            !m.DeclaringSyntaxReferences.IsEmpty &&
            (m.ReturnsVoid || m.ReturnType.Name is "Task" or "ValueTask" ||
             SymbolEqualityComparer.Default.Equals(m.ReturnType, type)));

    // The aggregate a sequence or a query holds: IEnumerable<B>, ModelQuery<B>, List<B>.
    private static INamedTypeSymbol? ElementOf(ITypeSymbol? type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return null;
        }

        return named.TypeArguments.Concat(named.AllInterfaces.SelectMany(static i => i.TypeArguments))
            .OfType<INamedTypeSymbol>()
            .FirstOrDefault(static t => AggregateShape.IsAggregate(t));
    }

    private static string Plural(string name)
    {
        if (name.EndsWith("s", StringComparison.Ordinal) || name.EndsWith("x", StringComparison.Ordinal))
        {
            return name + "es";
        }

        var consonantY = name.EndsWith("y", StringComparison.Ordinal) && name.Length > 1 &&
                         "aeiou".IndexOf(name[name.Length - 2]) < 0;
        return consonantY ? name.Substring(0, name.Length - 1) + "ies" : name + "s";
    }
}
