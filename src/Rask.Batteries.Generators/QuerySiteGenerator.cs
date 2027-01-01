using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Describes every <c>Query(() =&gt; …)</c> — or <c>Query(Read)</c>, a method group read as <c>() =&gt; Read()</c> —
///     of a component to the runtime: the aggregates its lambda reads — a save of
///     one reads it again — and the component state it reads them under — its key, so a <c>[QueryParam]</c> or a filter
///     that changes reads it again under the new value. And registers every <c>.On&lt;E&gt;()</c> a query names, so
///     <c>E</c> published reads it again.
/// </summary>
/// <remarks>
///     <para>
///         The registration is a module initializer in a <c>file</c> class beside the component, reaching private state
///         through <c>[UnsafeAccessor]</c>, so a component needs no <c>partial</c>. A call site is known by the member it is
///         in and its line, as <c>[CallerMemberName]</c> and <c>[CallerLineNumber]</c> give them to <c>Query</c>.
///     </para>
///     <para>
///         The key is what the lambda reads off the component, followed through the component's own methods and
///         computed properties: a field, a property, another query's data. A mutable class (a filter with setters) is
///         keyed by its settable properties, and a collection by its items, so a change made in place still moves the key.
///     </para>
/// </remarks>
[Generator]
public sealed partial class QuerySiteGenerator : IIncrementalGenerator
{
    /// <summary>RASK398: A query reads its own rows, so to know whether it has to be read again is to ask that again, without end.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class NotesPage : Component
    /// {
    ///     private Query<string> Notes => Query(async () => Notes.Data + await File.ReadAllTextAsync("notes.txt"));   // RASK398
    ///
    ///     protected override Component? Render() => null;
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class NotesPage : Component
    /// {
    ///     private Query<string> Notes => Query(() => File.ReadAllTextAsync("notes.txt"));
    ///
    ///     protected override Component? Render() => null;
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask398 = new(
        "RASK398",
        "A query reads its own rows",
        "'{0}' reads its own rows, so whether it has to be read again can't be told — read what the rows are made from, or keep the last ones in a field",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A query is read again when a value its lambda reads off the component changes, and another query's Data is such a value. "
                     + "Its own, read straight or in a member the lambda calls, would be asked for in order to answer itself.",
        helpLinkUri: DiagnosticHelp.Link("RASK398"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var sites = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Query" } or GenericNameSyntax { Identifier.ValueText: "Query" } or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Query", Expression: ThisExpressionSyntax } },
                static (ctx, token) => DescribeSite(ctx, token))
            .Where(static site => site is not null)
            .Select(static (site, _) => site!);

        var listeners = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "On" } } },
                static (ctx, token) => DescribeListener(ctx, token))
            .Where(static listener => listener is not null)
            .Select(static (listener, _) => listener!);

        context.RegisterSourceOutput(
            sites.Collect().Combine(listeners.Collect()),
            static (spc, all) => Emit(spc, all.Left, all.Right));
    }

    private static SiteModel? DescribeSite(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        var syntax = (InvocationExpressionSyntax)ctx.Node;
        if (QueryCalls.IsFramework(ctx.SemanticModel.Compilation) ||
            !IsQueryCall(ctx.SemanticModel, syntax, token) ||
            Holder(ctx.SemanticModel, syntax, token) is not { } holder)
        {
            return null;
        }

        var compilation = ctx.SemanticModel.Compilation;
        var reading = new SiteReading(compilation, holder.Component, holder.Member, token);
        if (LambdaOf(ctx.SemanticModel, syntax, token) is { } lambda)
        {
            reading.Walk(lambda.Body, 0);
            if (CapturesOutside(lambda))
            {
                reading.Unproven();
            }
        }
        else if (!ReadMethodGroup(ctx.SemanticModel, syntax, reading, token))
        {
            reading.Unproven();
        }

        return new SiteModel(
            holder.Component.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            holder.Component.Name,
            NamespaceOf(holder.Component),
            holder.Member,
            syntax.ArgumentList.OpenParenToken.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
            new EquatableArray<string>(reading.Reads.Select(static t => t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).OrderBy(static t => t, System.StringComparer.Ordinal)),
            new EquatableArray<string>(reading.Key),
            new EquatableArray<string>(reading.Accessors.OrderBy(static a => a, System.StringComparer.Ordinal)),
            new EquatableArray<string>(reading.PagedBy.OrderBy(static m => m, System.StringComparer.Ordinal)),
            new EquatableArray<string>(reading.Addressed.OrderBy(static m => m, System.StringComparer.Ordinal)),
            reading.UsesItems,
            reading.TenantOnly && reading.Key.Count == 0 && reading.Reads.Count > 0,
            reading.ReadsItself ? SymbolLocation.From(syntax.GetLocation()) : null);
    }

    // A local or a parameter of the member the lambda is written in: a value of this component's, not the tenant's.
    private static bool CapturesOutside(IAnonymousFunctionOperation lambda)
    {
        var span = lambda.Syntax.Span;
        return lambda.Body.DescendantsAndSelf().Any(operation =>
        {
            ISymbol? held = operation switch
            {
                ILocalReferenceOperation local => local.Local,
                IParameterReferenceOperation parameter => parameter.Parameter,
                _ => null,
            };

            return held is not null && !held.DeclaringSyntaxReferences.Any(reference =>
                reference.SyntaxTree == lambda.Syntax.SyntaxTree && span.Contains(reference.Span));
        });
    }

    private static ListenerModel? DescribeListener(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        var syntax = (InvocationExpressionSyntax)ctx.Node;
        if (QueryCalls.IsFramework(ctx.SemanticModel.Compilation) ||
            EventOfOn(ctx.SemanticModel, syntax, token) is not { } e ||
            !EventHandlerGenerator.IsEvent(e) ||
            Holder(ctx.SemanticModel, syntax, token) is not { } holder)
        {
            return null;
        }

        return new ListenerModel(
            holder.Component.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            holder.Component.Name,
            NamespaceOf(holder.Component),
            e.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
    }

    // The component a call is written in, and the member [CallerMemberName] names for it: none for a generic component
    // or one a file class beside it cannot name — nothing could register it.
    private static (INamedTypeSymbol Component, string Member)? Holder(SemanticModel model, SyntaxNode syntax, CancellationToken token)
    {
        var symbol = model.GetEnclosingSymbol(syntax.SpanStart, token);
        while (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
        {
            symbol = symbol.ContainingSymbol;
        }

        if (symbol?.ContainingType is not { } component || !QueryCalls.IsComponent(component) || component.IsGenericType ||
            component.ContainingType is not null || !model.Compilation.IsSymbolAccessibleWithin(component, model.Compilation.Assembly))
        {
            return null;
        }

        var member = symbol switch
        {
            IMethodSymbol { AssociatedSymbol: IPropertySymbol { IsIndexer: true } } => "Item",
            IMethodSymbol { AssociatedSymbol: { } associated } => associated.Name,
            _ => symbol.Name, // a constructor's name is ".ctor", as [CallerMemberName] gives it
        };

        return (component, member);
    }

    private static string NamespaceOf(INamedTypeSymbol type) =>
        type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "";

    private static void Emit(SourceProductionContext context, ImmutableArray<SiteModel> sites, ImmutableArray<ListenerModel> listeners)
    {
        var components = sites.Select(static s => (s.ComponentFqn, s.ComponentName, s.Namespace))
            .Concat(listeners.Select(static l => (l.ComponentFqn, l.ComponentName, l.Namespace)))
            .Distinct()
            .OrderBy(static c => c.ComponentFqn, System.StringComparer.Ordinal);

        foreach (var site in sites.Where(static site => site.ReadsItself is not null))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask398, site.ReadsItself!.ToLocation(), site.Member));
        }

        foreach (var (fqn, name, ns) in components)
        {
            var own = sites.Where(s => string.Equals(s.ComponentFqn, fqn, System.StringComparison.Ordinal))
                .Distinct()
                .OrderBy(static s => s.Member, System.StringComparer.Ordinal)
                .ThenBy(static s => s.Line)
                .ToList();
            var heard = listeners.Where(l => string.Equals(l.ComponentFqn, fqn, System.StringComparison.Ordinal))
                .Select(static l => l.EventFqn)
                .Distinct(System.StringComparer.Ordinal)
                .OrderBy(static e => e, System.StringComparer.Ordinal)
                .ToList();

            context.AddSource(
                fqn.Replace("global::", "") + ".Queries.g.cs",
                SourceText.From(Render(fqn, name, ns, own, heard), Encoding.UTF8));
        }
    }

    private static string Render(string fqn, string name, string ns, System.Collections.Generic.List<SiteModel> sites, System.Collections.Generic.List<string> heard)
    {
        var holder = "__" + name + "Queries";
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        if (ns.Length > 0)
        {
            s.Append("namespace ").Append(ns).AppendLine(";");
            s.AppendLine();
        }

        AppendRegister(s, fqn, holder, sites, heard);
        s.AppendLine("    }");
        for (var i = 0; i < sites.Count; i++)
        {
            if (sites[i].Key.Count == 0)
            {
                continue;
            }

            s.AppendLine();
            s.Append("    private static object?[] __Key").Append(i).Append('(').Append(fqn).AppendLine(" c) =>");
            s.Append("        [").Append(string.Join(", ", sites[i].Key)).AppendLine("];");
        }

        foreach (var accessor in sites.SelectMany(static site => site.Accessors).Distinct(System.StringComparer.Ordinal).OrderBy(static a => a, System.StringComparer.Ordinal))
        {
            s.AppendLine();
            s.AppendLine(accessor);
        }

        s.AppendLine("}");
        if (sites.Any(static site => site.UsesItems))
        {
            s.AppendLine();
            s.AppendLine(ItemsClass);
        }

        return s.ToString();
    }

    // The class's head and its module initializer, up to the body's closing brace.
    private static void AppendRegister(StringBuilder s, string fqn, string holder, System.Collections.Generic.List<SiteModel> sites, System.Collections.Generic.List<string> heard)
    {
        s.Append("file static class ").AppendLine(holder);
        s.AppendLine("{");
        s.AppendLine("    /// <summary>Describes the component's queries to the runtime.</summary>");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        for (var i = 0; i < sites.Count; i++)
        {
            var site = sites[i];
            var reads = string.Join(", ", site.Reads.Select(static r => "typeof(" + r + ")"));
            var line = site.Line.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (site.Shared)
            {
                // A read proven to depend on the tenant alone is shared by the tenant's sessions: it has no key to hand.
                s.Append("        global::Rask.Core.QuerySites.AddShared(typeof(").Append(fqn).Append("), ").Append(CodeText.Literal(site.Member))
                    .Append(", ").Append(line).Append(", [").Append(reads).AppendLine("]);");
                continue;
            }

            s.Append("        global::Rask.Core.QuerySites.Add(typeof(").Append(fqn).Append("), ").Append(CodeText.Literal(site.Member))
                .Append(", ").Append(line).Append(", [").Append(reads).Append("], ")
                .Append(site.Key.Count == 0 ? "null" : "static component => __Key" + i + "((" + fqn + ")component)")
                .AppendLine(");");
        }

        foreach (var site in sites.Where(static site => site.PagedBy.Count > 0))
        {
            // Another member it reads moves: its paging member goes back to the first page.
            s.Append("        global::Rask.Core.QuerySites.AddPaged(typeof(").Append(fqn).Append("), [")
                .Append(string.Join(", ", site.PagedBy.Select(CodeText.Literal))).Append("], [")
                .Append(string.Join(", ", site.Addressed.Where(member => !site.PagedBy.Contains(member, System.StringComparer.Ordinal)).Select(CodeText.Literal))).AppendLine("]);");
        }

        if (heard.Count > 0)
        {
            s.Append("        global::Rask.EventRegistry.ReplaceListeners(typeof(").Append(holder).AppendLine("),");
            s.AppendLine("            new (global::System.Type, global::System.Type, global::System.Func<object, global::Rask.IEvent, global::System.Threading.Tasks.Task>)[]");
            s.AppendLine("            {");
            foreach (var e in heard)
            {
                s.Append("                (typeof(").Append(fqn).Append("), typeof(").Append(e)
                    .AppendLine("), static (component, e) => ((global::Rask.Core.Component)component).ReloadOn(e)),");
            }

            s.AppendLine("            });");
        }

    }

    // A collection in a key, compared by its items: a set a handler adds to in place moves the key.
    private const string ItemsClass = """
        file sealed class __Items : global::System.IEquatable<__Items>
        {
            private readonly object?[] _items;

            private __Items(object?[] items) => _items = items;

            internal static __Items? Of(global::System.Collections.IEnumerable? items)
            {
                if (items is null)
                {
                    return null;
                }

                var all = new global::System.Collections.Generic.List<object?>();
                foreach (var item in items)
                {
                    all.Add(item);
                }

                return new __Items(all.ToArray());
            }

            public bool Equals(__Items? other) => other is not null && global::System.Linq.Enumerable.SequenceEqual(_items, other._items);

            public override bool Equals(object? obj) => Equals(obj as __Items);

            public override int GetHashCode() => _items.Length;
        }
        """;

    private sealed record SiteModel(
        string ComponentFqn,
        string ComponentName,
        string Namespace,
        string Member,
        int Line,
        EquatableArray<string> Reads,
        EquatableArray<string> Key,
        EquatableArray<string> Accessors,
        EquatableArray<string> PagedBy,
        EquatableArray<string> Addressed,
        bool UsesItems,
        bool Shared,
        SymbolLocation? ReadsItself);

    private sealed record ListenerModel(string ComponentFqn, string ComponentName, string Namespace, string EventFqn);
}
