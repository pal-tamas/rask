using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

// RASK023 — warn when an Img factory call omits Alt. Every informative image needs a text
// alternative (WCAG 1.1.1): without `alt`, screen readers fall back to announcing the file name or
// nothing at all. The fix is to pass a meaningful `Alt:`; for a purely decorative image, pass the
// empty string (`Alt: ""`) so assistive tech skips it. The warning fires only when no Alt argument
// is supplied at all — `Alt: ""` counts as supplied and stays quiet. Suppressible like any analyzer.
/// <summary>
///     A page everybody can use, with a keyboard or with a screen reader. Most of it is the right tag; the rest is a few words the eye
///     does not need.
/// </summary>
/// <remarks>
///     <para>
///         A <c>Button</c>, an <c>A</c>, a <c>Label</c> and a heading bring their focus, their keys and their name. An image says in
///         <c>Alt</c> what it shows, and <c>Alt("")</c> when it is only decoration; the build asks for it
///         (<see href="https://rask.sh/docs/guides/diagnostics/#rask023">RASK023</see>).
///     </para>
///     <list type="table">
///         <listheader><term>Write</term><description>When</description></listheader>
///         <item><term><c>.AriaLabel("Close")</c></term><description>a button shows only a sign</description></item>
///         <item><term><c>.AriaExpanded(open)</c></term><description>it opens and closes something</description></item>
///         <item><term><c>.AriaLive(AriaLive.Polite)</c></term><description>a text changes by itself and should be read out</description></item>
///         <item><term><c>.Lang("fr")</c></term><description>a few words are in another language</description></item>
///         <item><term><c>.Dir(Dir.Auto)</c></term><description>a text somebody typed, in a language you do not know</description></item>
///         <item><term><c>.Hidden()</c>, <c>.Inert()</c></term><description>something is not there, or cannot be used now</description></item>
///     </list>
///     <para>
///         Every <c>aria-</c> attribute has a step, and a wrong value does not compile. Draw it from the same field as what the eye sees.
///     </para>
///     <para><b>What happens by itself</b></para>
///     <list type="bullet">
///         <item><description>A refused form puts the focus into its first wrong field, and the field names its message.</description></item>
///         <item><description>A move to another page puts the focus into its <c>Main</c> and reads out its title. Give the layout a <c>Main</c>.</description></item>
///         <item><description>A link to the page you are on has <c>aria-current</c>, when it is a <c>NavLink</c>.</description></item>
///         <item><description>A dialog holds the focus, closes on Escape and gives the focus back.</description></item>
///         <item><description>A button whose work takes a moment says <c>aria-busy</c>, and a second press does nothing.</description></item>
///     </list>
///     <para><b>The common mistake</b></para>
///     <para>
///         A <c>Div</c> with <c>Role(AriaRole.Button)</c>. It is called a button and has neither focus nor keys: take a <c>Button</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Options : Component
/// {
///     private bool _open;
///
///     protected override Component? Render() =>
///         Div[
///             Button.AriaExpanded(_open).AriaControls("options").OnClick(() => _open = !_open)["Options"],
///             Div.Id("options").Hidden(!_open)[P["Nothing to choose yet."]],
///             Button.AriaLabel("Close")[Span.AriaHidden()["×"]],
///             Img.Src("/harbour.webp").Alt("The harbour at night")
///         ];
/// }
///     ]]></code>
/// </example>
/// <page address="accessibility" title="Accessibility" group="Frontend" order="20" steps="none" search="Accessible C# web pages: ARIA, focus, alt text" />
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ImgMissingAltAnalyzer : DiagnosticAnalyzer
{
    private const string ImgFullName = "Rask.Core.HTMLImageElement";
    private const string RaskCoreAssembly = "Rask.Core";
    private const string GeneratedClassName = "Generated";
    private const string AltParameter = "Alt";

    /// <summary>RASK023: Img is missing Alt text.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Logo : Component
    /// {
    ///     protected override Component? Render() => Img.Src("/logo.png");   // RASK023
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Logo : Component
    /// {
    ///     protected override Component? Render() => Img.Src("/logo.png").Alt("Shop logo");
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask023 = new(
        "RASK023",
        "Img is missing Alt text",
        "Img is created without Alt — name '.Alt(…)' with a text alternative, or '.Alt(\"\")' for a "
        + "decorative image, so screen readers don't announce the file name (WCAG 1.1.1)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        "Every informative image needs a text alternative. Pass a meaningful Alt:, or the empty "
        + "string (Alt: \"\") for a purely decorative image so assistive technology skips it.",
        DiagnosticHelp.Link("RASK023"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask023);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (string.Equals(start.Compilation.AssemblyName, RaskCoreAssembly, StringComparison.Ordinal))
            {
                return;
            }

            var img = start.Compilation.GetTypeByMetadataName(ImgFullName);
            if (img is null)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(
                ctx => Analyze(ctx, img),
                SyntaxKind.InvocationExpression,
                SyntaxKind.ElementAccessExpression,
                SyntaxKind.IdentifierName);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol img)
    {
        var node = (ExpressionSyntax)context.Node;
        var model = context.SemanticModel;

        // The FACTORY: a static `Generated.Img(...)` returning Rask.Core.Components.Img.
        if (node is InvocationExpressionSyntax invocation
            && model.GetSymbolInfo(invocation, context.CancellationToken).Symbol is IMethodSymbol method
            && method.IsStatic
            && string.Equals(method.ContainingType?.Name, GeneratedClassName, StringComparison.Ordinal)
            && string.Equals(method.Name, "Img", StringComparison.Ordinal)
            && SymbolEqualityComparer.Default.Equals(method.ReturnType, img))
        {
            if (!SuppliesAlt(invocation, method))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask023, NameLocation(invocation)));
            }

            return;
        }

        // A CHAIN. This analyzer used to look only for a method NAMED Img, so `Img.Src("/x")` — whose
        // outermost call is the `Src` SETTER, and whose bare form is not a call at all — never matched and
        // the alt check silently stopped firing on the spelling the docs teach (#704). An accessibility
        // check that does not run is worse than one that is noisy.
        if (!BuilderEntry.TryReadChain(
                node, model, context.CancellationToken, out var entry, out var built, out var steps)
            || !SymbolEqualityComparer.Default.Equals(built, img))
        {
            return;
        }

        if (!steps.Contains(AltParameter))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask023, entry.GetLocation()));
        }
    }

    // Alt may be passed by name (Alt: "...") or positionally. Positional arguments fill parameters
    // left-to-right and (per C# rules) precede any named argument, so Alt is supplied positionally
    // when its parameter index is within the leading positional-argument count.
    private static bool SuppliesAlt(InvocationExpressionSyntax invocation, IMethodSymbol method)
    {
        var altIndex = -1;
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            if (string.Equals(method.Parameters[i].Name, AltParameter, StringComparison.Ordinal))
            {
                altIndex = i;
                break;
            }
        }

        if (altIndex < 0)
        {
            return true; // No Alt parameter (shouldn't happen) — don't flag.
        }

        var positionalCount = 0;
        var sawNamed = false;
        foreach (var arg in invocation.ArgumentList.Arguments)
        {
            if (arg.NameColon is { } name)
            {
                sawNamed = true;
                if (string.Equals(name.Name.Identifier.ValueText, AltParameter, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            else if (!sawNamed)
            {
                positionalCount++;
            }
        }

        return altIndex < positionalCount;
    }

    private static Location NameLocation(InvocationExpressionSyntax inv) => inv.Expression switch
    {
        MemberAccessExpressionSyntax m => m.Name.GetLocation(),
        _ => inv.Expression.GetLocation()
    };
}
