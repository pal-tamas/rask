using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK043 — a component is being built from code that is not a component, with nothing importing the entries.
///     <para>
///         The chain's entries are <b>inherited members</b> inside a component. Everywhere else — a test class, a
///         static markup helper, a mail or job handler — they come from the project's generated <c>Markup</c>
///         class (<c>using static &lt;Root&gt;.Markup;</c> below the <c>namespace</c> line, or <c>Markup.X</c>).
///         Without it the simple name binds to the component <b>type</b>, and the compiler says <b>CS0119</b>
///         ("'Div' is a type, which is not valid in the given context") — or, for an element, whose type is named
///         after its DOM interface, <b>CS0103</b>. Nothing in either names Rask or the one line that fixes it. This
///         does, and the quick-fix writes the line.
///     </para>
///     <para>
///         RASK118 is the same mistake one dot later: <c>OrderReceipt.OrderId(…)</c>, written in a job or a mail
///         sender. The head binds to the component <b>type</b>, so the chain step reads as an instance member asked
///         of a type and the compiler says <b>CS0120</b> ("an object reference is required"), which reads like a
///         <c>static</c> problem and names neither Rask nor the Markup class that fixes it.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FactoryNotImportedAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rask043 = new(
        "RASK043",
        "A component name is used in a type that has no chain entries",
        "'{0}' is not a chain entry here, so this does not compile (CS0119 when it names a type, CS0103 when nothing does): '{1}' is not a component — write 'using static {2};' below the file's 'namespace' line, which puts every entry in reach by its bare name",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "Chain entries are members of a component; everywhere else — a test, a fixture, a mail or job "
                     + "handler, a static helper — they come from the project's own 'Markup' class, which Rask "
                     + "generates into the root namespace with the framework's tags, the project's components and "
                     + "every referenced component library's. 'using static <Root>.Markup;' below the file's "
                     + "'namespace' line imports them; a component declared in the file's own namespace is spelled "
                     + "'Markup.X', because C# reads the namespace's own types before the usings written inside it. "
                     + "Without either the name binds to the type, and the compiler reports CS0119, CS0120 or CS0021 "
                     + "— none of which says what is missing.",
        helpLinkUri: DiagnosticHelp.Link("RASK043"));

    private static readonly DiagnosticDescriptor Rask118 = new(
        "RASK118",
        "A chain step is called on a component type outside a component",
        "'{0}.{1}' asks the component type '{0}' for its step '{1}', so this does not compile (CS0120): '{0}' is a chain entry only inside a component, and '{2}' is not one — start the chain from '{3}' instead: 'Markup.{0}.{1}(…)', or 'using static {3};' below the file's 'namespace' line when '{0}' is declared in another namespace",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "A component is built from its chain entry — the member named after it — and entries are "
                     + "members of a component. In any other type (a job, a mail sender, a domain-event handler, a "
                     + "test) the name binds to the component TYPE, so its first step reads as an instance member "
                     + "asked of a type and the compiler reports CS0120. The project's generated 'Markup' class "
                     + "carries every entry: 'Markup.OrderReceipt.OrderId(…)' from anywhere under the root "
                     + "namespace, or 'using static <Root>.Markup;' below the 'namespace' line for the bare name.",
        helpLinkUri: DiagnosticHelp.Link("RASK118"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask043, Rask118);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var component = start.Compilation.GetTypeByMetadataName(ComponentSymbols.ComponentFullName);
            if (component is null || AppMarkupClass.Find(start.Compilation, start.Options) is not { } markup)
            {
                return;
            }

            // Both shapes a factory call takes: `Div(Class: "x")` and the children indexer that follows
            // it, `Div[…]`. Each binds the same failing simple name, so either one on its own is enough
            // to report — and reporting from both is what covers a call with no arguments.
            start.RegisterSyntaxNodeAction(
                ctx => Analyze(ctx, component, markup, ((InvocationExpressionSyntax)ctx.Node).Expression),
                SyntaxKind.InvocationExpression);
            start.RegisterSyntaxNodeAction(
                ctx => Analyze(ctx, component, markup, ((ElementAccessExpressionSyntax)ctx.Node).Expression),
                SyntaxKind.ElementAccessExpression);

            // The chain's own shape, `OrderReceipt.OrderId(…)` / `Div.Class(…)`: the head is the entry, and
            // the step after the dot is what the compiler trips on.
            start.RegisterSyntaxNodeAction(ctx => AnalyzeStep(ctx, component, markup), SyntaxKind.SimpleMemberAccessExpression);
        });
    }

    private static void AnalyzeStep(SyntaxNodeAnalysisContext context, INamedTypeSymbol component, INamedTypeSymbol markup)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        if (access.Expression is not SimpleNameSyntax head || IsInNameof(access))
        {
            return;
        }

        var enclosing = context.ContainingSymbol?.ContainingType;
        if (enclosing is null || BuilderEntry.IsEntryHost(enclosing, component))
        {
            return;
        }

        if (Bound(context, head) is { } type)
        {
            // A static member of a component (`Card.Url()`, a constant) is reached through its type on
            // purpose; only an instance member — a step — is the one asked of the wrong thing.
            if (BuilderEntry.DerivesFromComponent(type, component) && NamesInstanceMember(context, access))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask118, access.GetLocation(), FixProperties(context, markup, type.Name, type, enclosing), type.Name,
                    access.Name.Identifier.ValueText, enclosing.ToDisplayString(), markup.ToDisplayString()));
            }

            return;
        }

        if (FrameworkEntry(context, head) is { } element)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask043, head.GetLocation(), FixProperties(context, markup, head.Identifier.ValueText, element, enclosing), head.Identifier.ValueText,
                enclosing.ToDisplayString(), markup.ToDisplayString()));
        }
    }

    // `nameof(OrderReceipt.OrderId)` names an instance member through its type, and that is legal C#.
    private static bool IsInNameof(SyntaxNode node) =>
        node.Ancestors().OfType<InvocationExpressionSyntax>().Any(static call =>
            call.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" });

    private static bool NamesInstanceMember(SyntaxNodeAnalysisContext context, MemberAccessExpressionSyntax access)
    {
        var info = context.SemanticModel.GetSymbolInfo(access, context.CancellationToken);
        return info.Symbol is { } symbol
            ? IsInstanceMember(symbol)
            : info.CandidateSymbols.Any(IsInstanceMember);
    }

    private static bool IsInstanceMember(ISymbol symbol) =>
        symbol is { IsStatic: false, Kind: SymbolKind.Property or SymbolKind.Method or SymbolKind.Field or SymbolKind.Event };

    private static void Analyze(
        SyntaxNodeAnalysisContext context, INamedTypeSymbol component, INamedTypeSymbol markup, ExpressionSyntax target)
    {
        // A qualified call (`Markup.Div(…)`, `Parts.Loading()`) already says where it comes from; only
        // a bare simple name can be the one that lost to its own type.
        if (target is not SimpleNameSyntax name)
        {
            return;
        }

        if ((Bound(context, name) ?? FrameworkEntry(context, name)) is not { } type
            || !BuilderEntry.DerivesFromComponent(type, component)
            || type.ContainingNamespace is not { IsGlobalNamespace: false })
        {
            return;
        }

        // Inside a component — or any other RaskMarkup host — this cannot happen: the entry is a member
        // of the enclosing type and wins the lookup outright, and if it somehow did, the answer there is
        // the chain, not an import.
        var enclosing = context.ContainingSymbol?.ContainingType;
        if (enclosing is null || BuilderEntry.IsEntryHost(enclosing, component))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask043,
            name.GetLocation(),
            FixProperties(context, markup, type.Name, type, enclosing),
            type.Name,
            enclosing.ToDisplayString(),
            markup.ToDisplayString()));
    }

    // What the quick-fix needs: the class to import or qualify with — only when it carries the entry at all — and
    // whether importing it would reach the name from here.
    private static ImmutableDictionary<string, string?> FixProperties(
        SyntaxNodeAnalysisContext context, INamedTypeSymbol markup, string entry, INamedTypeSymbol component, INamedTypeSymbol enclosing)
    {
        var properties = ImmutableDictionary<string, string?>.Empty;
        if (markup.GetMembers(entry).IsEmpty)
        {
            return properties;
        }

        properties = properties.Add(AppMarkupClass.Property, markup.ToDisplayString());
        return AppMarkupClass.ImportReaches(component, enclosing, context.Node, context.SemanticModel, context.CancellationToken)
            ? properties
            : properties.Add(AppMarkupClass.QualifyProperty, "true");
    }

    // A name that resolved to nothing but is one of the framework's entries: an element's type is named
    // after its DOM interface (HTMLDivElement), so outside a host `Div` no longer loses to a type — it simply
    // does not exist (CS0103), and says just as little about why.
    private static INamedTypeSymbol? FrameworkEntry(SyntaxNodeAnalysisContext context, SimpleNameSyntax name)
    {
        var info = context.SemanticModel.GetSymbolInfo(name, context.CancellationToken);
        if (info.Symbol is not null || info.CandidateSymbols.Length != 0
            || context.SemanticModel.Compilation.GetTypeByMetadataName("Rask.Markup") is not { } markup)
        {
            return null;
        }

        foreach (var member in markup.GetMembers(name.Identifier.ValueText))
        {
            if (member is IPropertySymbol { IsStatic: true, Type: INamedTypeSymbol produced })
            {
                return produced;
            }
        }

        return null;
    }

    // The component type the name resolved to, or null. The expression does not compile, so the symbol
    // may arrive as the bound one (Roslyn binds `Div(…)` to the type and reports CS0119) or as a
    // candidate — take either, and only when it really is a named type rather than a method group.
    private static INamedTypeSymbol? Bound(SyntaxNodeAnalysisContext context, SimpleNameSyntax name)
    {
        var info = context.SemanticModel.GetSymbolInfo(name, context.CancellationToken);
        if (info.Symbol is INamedTypeSymbol bound)
        {
            return bound;
        }

        foreach (var candidate in info.CandidateSymbols)
        {
            if (candidate is INamedTypeSymbol named)
            {
                return named;
            }
        }

        return null;
    }
}
