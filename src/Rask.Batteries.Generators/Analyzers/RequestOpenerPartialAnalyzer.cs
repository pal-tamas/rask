using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK361 — an opener takes the generated <c>CreateRequest</c> or <c>UpdateRequest</c> on an aggregate that is not
///     declared <c>partial</c>: the request is nested in the aggregate, so it is never written, and the opener would meet a
///     bare CS0246. The quick-fix declares the aggregate partial (Fix all).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RequestOpenerPartialAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK361";

    /// <summary>A request opener on an aggregate that is not partial: '{0}.{1}' takes the generated {2}, which is nested in {0}, but {0} is not declared partial, so it is never written — declare it 'partial class {0}'.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class Order : Aggregate<OrderId>   // RASK361 at the opener below
    /// {
    ///     public int Quantity { get; private set; }
    ///
    ///     public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public int Quantity { get; private set; }
    ///
    ///     public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask361 = new(
        Id,
        "A request opener on an aggregate that is not partial",
        "'{0}.{1}' takes the generated {2}, which is nested in {0}, but {0} is not declared partial, so it is never written — declare it 'partial class {0}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "CreateRequest and UpdateRequest are generated from what an aggregate stores, nested in it, as a part of "
                     + "the partial class the generator writes. An opener that takes one — 'public static Task<X> Create(CreateRequest r) "
                     + "=> Create<X>(r);', 'public void Update(UpdateRequest r) => base.Update(r);' — on an aggregate not declared "
                     + "partial names a type that is never written. The quick-fix adds 'partial'.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask361);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(Analyze, SymbolKind.NamedType);
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        var aggregate = (INamedTypeSymbol)context.Symbol;
        if (!CrudNamesAnalyzer.HasEntries(aggregate) || AggregateShape.IsPartialClass(aggregate))
        {
            return;
        }

        // One per aggregate: the one 'partial' fixes every opener of it.
        var opener = aggregate.GetMembers().OfType<IMethodSymbol>()
            .Select(static m => (Method: m, Request: RequestTaken(m)))
            .FirstOrDefault(o => o.Request is not null && IsOpener(o.Method, aggregate, context));
        if (opener.Method is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask361, opener.Method.Locations.FirstOrDefault(), aggregate.Name, opener.Method.Name, opener.Request));
        }
    }

    // The generated request a parameter names, still unwritten: `CreateRequest r`.
    private static string? RequestTaken(IMethodSymbol method) =>
        method.Parameters
            .Select(static p => p.Type)
            .FirstOrDefault(static t => t.TypeKind == TypeKind.Error &&
                                        (string.Equals(t.Name, OpenerShape.CreateRequest, StringComparison.Ordinal) ||
                                         string.Equals(t.Name, OpenerShape.UpdateRequest, StringComparison.Ordinal)))
            ?.Name;

    // Read off the syntax: an analyzer is handed no model to make here.
    private static bool IsOpener(IMethodSymbol method, INamedTypeSymbol aggregate, SymbolAnalysisContext context) =>
        OpenerShape.CreateOpener(method, aggregate, static _ => null, context.CancellationToken) is not null ||
        OpenerShape.UpdateOpener(method, aggregate, static _ => null, context.CancellationToken) is not null;
}
