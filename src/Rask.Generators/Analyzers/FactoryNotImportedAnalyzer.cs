using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK043 — a component or a tag is built in code that is not a component.
///     <para>
///         Markup is written in a component, a test (<c>: ComponentTest</c>) or a mail (<c>: Mail</c>): there the chain's
///         entries are <b>members</b>. In any other type — a static helper, a job handler — the simple name binds to the
///         component <b>type</b>,
///         and the compiler says <b>CS0119</b> ("'Div' is a type, which is not valid in the given context") — or, for
///         an element, whose type is named after its DOM interface, <b>CS0103</b>. Nothing in either names Rask or the
///         fix. This does: make the type a component, a test or a mail.
///     </para>
///     <para>
///         RASK118 is the same mistake one dot later: <c>OrderReceipt.OrderId(…)</c>, written in a job or a mail
///         sender. The head binds to the component <b>type</b>, so the chain step reads as an instance member asked
///         of a type and the compiler says <b>CS0120</b> ("an object reference is required"), which reads like a
///         <c>static</c> problem and names neither Rask nor the fix.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FactoryNotImportedAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK043: Markup is written outside a component, a test or a mail.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Spinner : Component
    /// {
    ///     protected override Component? Render() => Div["Loading"];
    /// }
    ///
    /// public static class Parts
    /// {
    ///     public static object Wait() => Spinner();   // RASK043
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Spinner : Component
    /// {
    ///     protected override Component? Render() => Div["Loading"];
    /// }
    ///
    /// public sealed partial class Wait : Component
    /// {
    ///     protected override Component? Render() => Spinner;
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask043 = new(
        "RASK043",
        "Markup is written outside a component, a test or a mail",
        "Markup is written in a component, a test or a mail: make '{1}' one (class {2} : Component, partial class {2} : ComponentTest, or partial class {2} : Mail) — '{0}' is a chain entry only there, so this does not compile (CS0119 when it names a type, CS0103 when nothing does)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "Chain entries — the framework's tags, the project's components and every referenced component "
                     + "library's — are members of a component, a test (Rask.Testing.ComponentTest) and a mail "
                     + "(Rask.Mailing.Mail), and markup is written only there. In any other type — a fixture, a job "
                     + "handler, a static helper — the name binds to the type, and the compiler reports CS0119, CS0120 "
                     + "or CS0021, none of which says what is missing. Make the type a component, a test or a mail "
                     + "(declared 'partial'), or move the markup into one.",
        helpLinkUri: DiagnosticHelp.Link("RASK043"));

    /// <summary>RASK118: A chain step is called on a component type outside a component.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Greeting : Component
    /// {
    ///     public string? Who { get; set; }
    ///
    ///     protected override Component? Render() => P["Hello, ", Who];
    /// }
    ///
    /// public static class Reminders
    /// {
    ///     public static string Draw() => Greeting.Who("Ada").ToHtml();   // RASK118
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Greeting : Component
    /// {
    ///     public string? Who { get; set; }
    ///
    ///     protected override Component? Render() => P["Hello, ", Who];
    /// }
    ///
    /// public sealed partial class Reminders : Component
    /// {
    ///     protected override Component? Render() => Greeting.Who("Ada");
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask118 = new(
        "RASK118",
        "A chain step is called on a component type outside a component",
        "Markup is written in a component, a test or a mail: make '{2}' one (class {3} : Component, partial class {3} : ComponentTest, or partial class {3} : Mail) — '{0}.{1}' asks the component type '{0}' for its step '{1}', so this does not compile (CS0120)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "A component is built from its chain entry — the member named after it — and entries are "
                     + "members of a component. In any other type (a job, a mail sender, a domain-event handler, a "
                     + "test) the name binds to the component TYPE, so its first step reads as an instance member "
                     + "asked of a type and the compiler reports CS0120. Markup is written in a component, a test "
                     + "(: ComponentTest) or a mail (: Mail): make the type one, or move the markup into one.",
        helpLinkUri: DiagnosticHelp.Link("RASK118"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask043, Rask118);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(ComponentSymbols.ComponentFullName) is not { } component)
            {
                return;
            }

            // Both shapes a factory call takes: `Div(Class: "x")` and the children indexer that follows
            // it, `Div[…]`. Each binds the same failing simple name, so either one on its own is enough
            // to report — and reporting from both is what covers a call with no arguments.
            start.RegisterSyntaxNodeAction(
                ctx => Analyze(ctx, component, ((InvocationExpressionSyntax)ctx.Node).Expression),
                SyntaxKind.InvocationExpression);
            start.RegisterSyntaxNodeAction(
                ctx => Analyze(ctx, component, ((ElementAccessExpressionSyntax)ctx.Node).Expression),
                SyntaxKind.ElementAccessExpression);

            // The chain's own shape, `OrderReceipt.OrderId(…)` / `Div.Class(…)`: the head is the entry, and
            // the step after the dot is what the compiler trips on.
            start.RegisterSyntaxNodeAction(ctx => AnalyzeStep(ctx, component), SyntaxKind.SimpleMemberAccessExpression);
        });
    }

    private static void AnalyzeStep(SyntaxNodeAnalysisContext context, INamedTypeSymbol component)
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
                    Rask118, access.GetLocation(), type.Name, access.Name.Identifier.ValueText,
                    enclosing.ToDisplayString(), enclosing.Name));
            }

            return;
        }

        if (FrameworkEntry(context, head) is not null)
        {
            Report(context, head, head.Identifier.ValueText, enclosing);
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

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol component, ExpressionSyntax target)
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
        // of the enclosing type and wins the lookup outright.
        var enclosing = context.ContainingSymbol?.ContainingType;
        if (enclosing is null || BuilderEntry.IsEntryHost(enclosing, component))
        {
            return;
        }

        Report(context, name, name.Identifier.ValueText, enclosing);
    }

    private static void Report(SyntaxNodeAnalysisContext context, SyntaxNode at, string entry, INamedTypeSymbol enclosing) =>
        context.ReportDiagnostic(Diagnostic.Create(
            Rask043, at.GetLocation(), entry, enclosing.ToDisplayString(), enclosing.Name));

    // A name that resolved to nothing but is one of the framework's entries: an element's type is named
    // after its DOM interface (HTMLDivElement), so outside a component `Div` does not lose to a type — it simply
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
