using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK378 — a page's write keyed by a row its query projects to a type of the app's own with no version:
///     <c>Query(() =&gt; Supply.Where(…).Select(s =&gt; new SupplyRow(s.Id, s.Name)))</c> and, in a handler,
///     <c>Supply.Close(row.Id)</c>. An entry called with no version is checked against the version the page showed; a row
///     that carries none shows no version, so the write is not checked at all.
/// </summary>
/// <remarks>
///     <para>
///         Reported at the key of the write, for every write of the component keyed by <c>x.Id</c> of a row one of its
///         queries projects — a <c>new Row(…)</c> or <c>new Row { … }</c> in a <c>Select</c> inside a <c>Query(…)</c>
///         lambda — when the call gives no version itself, and at the <c>row.Id</c> handed to a method of the component that
///         keys such a write by it (<c>Remove(row.Id)</c>). A row whose query reads more than one aggregate is reported
///         even with a <c>Version</c>: whose version it holds cannot be told, so the page checks nothing — the call gives
///         the version itself (<c>Supply.Close(row.Id, row.Version)</c>).
///     </para>
///     <para>
///         The quick-fix adds a <c>RowVersion Version</c> to a positional record (after its <c>Id</c>) and
///         <c>s.Version</c> to each projection, when the query reads that one aggregate and every <c>new Row(…)</c> is one
///         of them (<see cref="FixableProperty" />).
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ProjectedRowWriteAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Set ("true") when the quick-fix can add the version: one aggregate read, a positional record built positionally.</summary>
    public const string FixableProperty = "Fixable";

    internal const string Id = "RASK378";

    private const string RowVersionName = "Rask.Values.RowVersion";

    /// <summary>A page's write keyed by a projected row is not checked against what the page showed: '{0}' is keyed by a row of '{1}' {2}, so the page cannot check the write against the version the reader saw: {3}.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public bool Active { get; private set; }
    ///
    ///     public void Retire() => Active = false;
    /// }
    ///
    /// public sealed record ProductRow(ProductId Id, string Name);
    ///
    /// public sealed partial class Products : Component
    /// {
    ///     private Query<List<ProductRow>> Rows => Query(() => Product.Where(p => p.Active).Select(p => new ProductRow(p.Id, p.Name)));
    ///
    ///     private Task Remove(ProductRow row) => Product.Retire(row.Id);   // RASK378
    ///
    ///     protected override Component? Render() => P["Products"];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public bool Active { get; private set; }
    ///
    ///     public void Retire() => Active = false;
    /// }
    ///
    /// public sealed record ProductRow(ProductId Id, RowVersion Version, string Name);
    ///
    /// public sealed partial class Products : Component
    /// {
    ///     private Query<List<ProductRow>> Rows => Query(() => Product.Where(p => p.Active).Select(p => new ProductRow(p.Id, p.Version, p.Name)));
    ///
    ///     private Task Remove(ProductRow row) => Product.Retire(row.Id);
    ///
    ///     protected override Component? Render() => P["Products"];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask378 = new(
        Id,
        "A page's write keyed by a projected row is not checked against what the page showed",
        "'{0}' is keyed by a row of '{1}' {2}, so the page cannot check the write against the version the reader saw: {3}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An entry a page's event calls with no version — Supply.Close(row.Id) — is checked against the version the "
                     + "page showed. A row a query projects to a type of the app's own (.Select(s => new SupplyRow(s.Id, s.Name))) "
                     + "shows no version, so the write is not checked: carry the aggregate's Version in the projection "
                     + "(new SupplyRow(s.Id, s.Version, s.Name)). A projection whose query reads more than one aggregate cannot "
                     + "say whose version it holds: the call gives it (Supply.Close(row.Id, row.Version)).",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask378);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (QueryCalls.IsFramework(start.Compilation) || start.Compilation.GetTypeByMetadataName(RowVersionName) is not { } rowVersion)
            {
                return;
            }

            var compilation = start.Compilation;
            start.RegisterSymbolStartAction(symbolStart =>
            {
                if (symbolStart.Symbol is not INamedTypeSymbol component || !QueryCalls.IsComponent(component))
                {
                    return;
                }

                var projections = new ConcurrentDictionary<INamedTypeSymbol, ConcurrentBag<Projection>>(SymbolEqualityComparer.Default);
                var writes = new ConcurrentBag<Write>();
                var handed = new HandedKeys(component);
                symbolStart.RegisterOperationAction(c =>
                {
                    if (!SymbolEqualityComparer.Default.Equals(c.ContainingSymbol.ContainingType, component))
                    {
                        return;
                    }

                    var call = (IInvocationOperation)c.Operation;
                    if (QueryCalls.IsQuery(call.TargetMethod))
                    {
                        Projected(call, compilation, rowVersion, projections);
                    }
                    else if (KeyOf(call, rowVersion) is not { } key)
                    {
                        handed.Pass(call);
                    }
                    else if (RowOf(key) is { } row)
                    {
                        writes.Add(new Write(call, key, row));
                    }
                    else
                    {
                        handed.Write(key);
                    }
                }, OperationKind.Invocation);

                symbolStart.RegisterSymbolEndAction(end =>
                {
                    foreach (var (write, made) in writes.Concat(handed.Writes()).Where(w => projections.ContainsKey(w.Row)).Select(w => (w, projections[w.Row])))
                    {
                        Report(end, write, made);
                    }
                });
            }, SymbolKind.NamedType);
        });
    }

    private static void Report(SymbolAnalysisContext end, Write write, ConcurrentBag<Projection> made)
    {
        if (Unchecked(made) is not { } reason)
        {
            return;
        }

        var properties = made.All(static p => p.Fixable && !p.HasVersion && p.ReadsOne)
            ? ImmutableDictionary<string, string?>.Empty.Add(FixableProperty, "true")
            : ImmutableDictionary<string, string?>.Empty;
        end.ReportDiagnostic(Diagnostic.Create(
            Rask378, write.Key.Syntax.GetLocation(), made.Select(static p => p.Location), properties,
            write.Call.Syntax.ToString(), write.Row.Name, reason.Shape, reason.Fix));
    }

    // Why the rows of a type the component's queries project show no version — none in some projection, or a query that
    // reads more than one aggregate — or null when every projection shows it.
    private static (string Shape, string Fix)? Unchecked(IEnumerable<Projection> made)
    {
        var all = made.ToArray();
        if (all.Any(static p => !p.HasVersion))
        {
            return ("that the page's query projects with no Version", "carry the aggregate's Version in the projection, after its Id");
        }

        return all.Any(static p => !p.ReadsOne)
            ? ("that a query reading more than one aggregate projects", "give the version in the call (row.Version)")
            : null;
    }

    // The rows `query`'s lambda projects to a type of the app's own: each `new Row(…)` or `new Row { … }` in a Select.
    private static void Projected(
        IInvocationOperation query, Compilation compilation, INamedTypeSymbol rowVersion,
        ConcurrentDictionary<INamedTypeSymbol, ConcurrentBag<Projection>> into)
    {
        if (QueryCalls.LambdaOf(query) is not { Body: { } body })
        {
            return;
        }

        HashSet<INamedTypeSymbol>? reads = null;
        foreach (var creation in body.DescendantsAndSelf().OfType<IObjectCreationOperation>().Where(c => IsProjection(c, rowVersion)))
        {
            if (reads is null)
            {
                reads = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
                QueryCalls.CollectReads(body, compilation, reads);
            }

            var row = (INamedTypeSymbol)creation.Type!;
            var projection = new Projection(
                creation.Syntax.GetLocation(),
                IsVersion(Property(row, "Version")?.Type, rowVersion),
                reads.Count == 1,
                Positional(row, creation));
            into.GetOrAdd(row.OriginalDefinition, static _ => new ConcurrentBag<Projection>()).Add(projection);
        }
    }

    // A row of the app's own with an Id, built in a Select over rows that carry a Version.
    private static bool IsProjection(IObjectCreationOperation creation, INamedTypeSymbol rowVersion) =>
        creation.Type is INamedTypeSymbol row && row.DeclaringSyntaxReferences.Length > 0 && !AggregateShape.IsEntity(row) &&
        Property(row, "Id") is not null && Selector(creation) is { } selector &&
        selector.Symbol.Parameters.FirstOrDefault()?.Type is INamedTypeSymbol source &&
        IsVersion(Property(source, "Version")?.Type, rowVersion);

    // What `Supply.Close(row.Id)` is keyed by: the first argument of a static write of an aggregate, with no version given.
    private static IOperation? KeyOf(IInvocationOperation call, INamedTypeSymbol rowVersion)
    {
        var method = call.TargetMethod;
        if (!method.IsStatic || method.Name.StartsWith("Create", StringComparison.Ordinal) ||
            method.Name.StartsWith("DryRun", StringComparison.Ordinal) || method.Name.StartsWith("Validate", StringComparison.Ordinal) ||
            !QueryCalls.IsDataWrite(call))
        {
            return null;
        }

        if (call.Arguments.Any(a => IsVersion(a.Parameter?.Type, rowVersion) && a.ArgumentKind != ArgumentKind.DefaultValue &&
                                    QueryCalls.Unwrap(a.Value) is not ILiteralOperation { ConstantValue: { HasValue: true, Value: null } }))
        {
            return null;
        }

        return call.Arguments.Where(static a => a.ArgumentKind == ArgumentKind.Explicit).OrderBy(static a => a.Syntax.SpanStart).FirstOrDefault()?.Value;
    }

    // The type of the row whose Id `key` is.
    private static INamedTypeSymbol? RowOf(IOperation key) =>
        QueryCalls.Unwrap(key) is IPropertyReferenceOperation { Property.Name: "Id", Instance.Type: INamedTypeSymbol row } ? row.OriginalDefinition : null;

    // The Select lambda `creation` is the body of: `s => new Row(…)`, handed to a `Select`.
    private static IAnonymousFunctionOperation? Selector(IOperation creation)
    {
        for (var at = creation.Parent; at is not null; at = at.Parent)
        {
            if (at is not IAnonymousFunctionOperation lambda)
            {
                continue;
            }

            var up = lambda.Parent;
            while (up is IDelegateCreationOperation or IConversionOperation)
            {
                up = up.Parent;
            }

            return up is IArgumentOperation { Parent: IInvocationOperation { TargetMethod.Name: "Select" } } ? lambda : null;
        }

        return null;
    }

    // A positional record built with one argument per parameter, none named: the fix adds the version to both.
    private static bool Positional(INamedTypeSymbol row, IObjectCreationOperation creation) =>
        row.IsRecord && creation.Initializer is null && creation.Syntax is ObjectCreationExpressionSyntax &&
        creation.Constructor is { Parameters.Length: > 0 } constructor &&
        constructor.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is RecordDeclarationSyntax { ParameterList: not null } &&
        creation.Arguments.All(static a => a.ArgumentKind == ArgumentKind.Explicit && a.Syntax is ArgumentSyntax { NameColon: null }) &&
        creation.Arguments.Length == constructor.Parameters.Length;

    private static IPropertySymbol? Property(INamedTypeSymbol type, string name)
    {
        for (var at = type; at is not null; at = at.BaseType)
        {
            if (at.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic) is { } property)
            {
                return property;
            }
        }

        return null;
    }

    private static bool IsVersion(ITypeSymbol? type, INamedTypeSymbol rowVersion) =>
        type is INamedTypeSymbol named &&
        (SymbolEqualityComparer.Default.Equals(named, rowVersion) ||
         (named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T &&
          SymbolEqualityComparer.Default.Equals(named.TypeArguments[0], rowVersion)));

    private sealed record Projection(Location Location, bool HasVersion, bool ReadsOne, bool Fixable);

    private sealed record Write(IInvocationOperation Call, IOperation Key, INamedTypeSymbol Row);

    // A key handed on through the component's own methods: `OnClick(() => Remove(row.Id))` and `Remove(int id) => Supply.Delete(id)`.
    private sealed class HandedKeys(INamedTypeSymbol component)
    {
        private readonly ConcurrentBag<IParameterSymbol> _written = new();
        private readonly ConcurrentBag<(IParameterSymbol From, IParameterSymbol To)> _passed = new();
        private readonly ConcurrentBag<(IParameterSymbol To, Write Write)> _rows = new();

        // A write keyed by a parameter of the method it stands in.
        public void Write(IOperation key)
        {
            if (ParameterOf(key) is { } parameter)
            {
                _written.Add(parameter);
            }
        }

        // A call of a method of the component's: which of its parameters is given a row's Id, or a parameter handed on.
        public void Pass(IInvocationOperation call)
        {
            if (!SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, component))
            {
                return;
            }

            foreach (var argument in call.Arguments)
            {
                if (argument.Parameter?.OriginalDefinition is not { } to)
                {
                    continue;
                }

                if (RowOf(argument.Value) is { } row)
                {
                    _rows.Add((to, new Write(call, argument.Value, row)));
                }
                else if (ParameterOf(argument.Value) is { } from)
                {
                    _passed.Add((from, to));
                }
            }
        }

        // The calls that hand a row's Id to a parameter a write is keyed by, however many methods on.
        public IEnumerable<Write> Writes()
        {
            var written = new HashSet<IParameterSymbol>(_written, SymbolEqualityComparer.Default);
            for (var grew = true; grew;)
            {
                // Each round takes the keys one method further back.
                grew = false;
                foreach (var (from, to) in _passed)
                {
                    grew |= written.Contains(to) && written.Add(from);
                }
            }

            return _rows.Where(r => written.Contains(r.To)).Select(static r => r.Write);
        }

        private static IParameterSymbol? ParameterOf(IOperation key) => (QueryCalls.Unwrap(key) as IParameterReferenceOperation)?.Parameter.OriginalDefinition;
    }
}
