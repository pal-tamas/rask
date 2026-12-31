using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static Rask.Generators.ComponentSymbols;

namespace Rask.Generators;

/// <summary>
///     Pairs sibling <c>.css</c> files with their component classes (e.g.
///     <c>Counter.cs</c> ↔ <c>Counter.css</c>) and emits a module initializer that registers
///     the CSS into <c>ScopedCssRegistry</c>. Replaces the inline
///     <c>protected override string? Css =&gt; "..."</c> pattern.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class ComponentScopedCssGenerator : IIncrementalGenerator
{
    /// <summary>RASK015: Orphan scoped-CSS file.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// Features/Cart/Cart.cs
    /// Features/Cart/Cart.css
    /// Features/Cart/Summary.css      // RASK015: no component named Summary in this folder
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// Features/Cart/Cart.cs
    /// Features/Cart/Cart.css
    /// Features/Cart/CartSummary.cs
    /// Features/Cart/CartSummary.css
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask015 = new(
        "RASK015",
        "Orphan scoped-CSS file",
        "Scoped-CSS file '{0}' has no matching component class — add a Component subclass named '{1}' in the "
        + "same folder, rename the file to match one, or set "
        + "<RaskScopedCssAutoInclude>false</RaskScopedCssAutoInclude> if it is a global stylesheet",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Scoped CSS is matched to its component by file name and folder, so a stylesheet with no "
                     + "component of that name beside it is scoped to nothing and would never be served. A global "
                     + "stylesheet belongs under wwwroot/ (already excluded), is imported by the app's own one, or opts out via RaskScopedCssAutoInclude.",
        helpLinkUri: DiagnosticHelp.Link("RASK015"));

    /// <summary>RASK016: Ambiguous scoped-CSS match.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// Features/Cart/Card.cs          // namespace Shop.Features.Cart, class Card
    /// Features/Cart/PaymentCard.cs   // namespace Shop.Features.Payment, class Card
    /// Features/Cart/Card.css         // RASK016: two components named Card in this folder
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// Features/Cart/Card.cs          // namespace Shop.Features.Cart, class Card
    /// Features/Cart/Card.css
    /// Features/Payment/Card.cs       // namespace Shop.Features.Payment, class Card
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask016 = new(
        "RASK016",
        "Ambiguous scoped-CSS match",
        "Scoped-CSS file '{0}' matches multiple component classes named '{1}': {2}. Move one to disambiguate.",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "The scope is keyed on the component the file matches, so two candidates make the pairing "
                     + "arbitrary — and the wrong one would silently take the styles.",
        helpLinkUri: DiagnosticHelp.Link("RASK016"));

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var components = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax c
                                    && c.BaseList is { Types.Count: > 0 }
                                    && !c.Modifiers.Any(m => m.IsKind(SyntaxKind.AbstractKeyword)),
                static (ctx, _) => GetComponentInfo(ctx))
            .Where(static c => c is not null)
            .Select(static (c, _) => c!.Value);

        var cssFiles = context.AdditionalTextsProvider
            .Where(static f => f.Path.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
            .Select(static (f, ct) => new CssFile(f.Path, f.GetText(ct)?.ToString() ?? string.Empty));

        var combined = components.Collect().Combine(cssFiles.Collect());

        context.RegisterSourceOutput(combined,
            static (spc, t) => Emit(spc, t.Left, t.Right));
    }

    private static ComponentInfo? GetComponentInfo(GeneratorSyntaxContext ctx)
    {
        if (ctx.Node is not ClassDeclarationSyntax classDecl)
        {
            return null;
        }

        if (ctx.SemanticModel.GetDeclaredSymbol(classDecl) is not INamedTypeSymbol symbol)
        {
            return null;
        }

        if (symbol.IsAbstract || symbol.IsGenericType || symbol.IsUnboundGenericType)
        {
            return null;
        }

        if (!InheritsFromComponent(symbol))
        {
            return null;
        }

        var path = classDecl.SyntaxTree.FilePath;
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var fqn = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new ComponentInfo(symbol.Name, fqn, path);
    }

    private static void Emit(
        SourceProductionContext spc,
        ImmutableArray<ComponentInfo> components,
        ImmutableArray<CssFile> cssFiles)
    {
        if (cssFiles.IsDefaultOrEmpty)
        {
            return;
        }

        var byDirAndName = IndexByDirectoryAndName(components);

        var pairs = new List<(ComponentInfo Component, string Css)>();
        var emittedFqns = new HashSet<string>(StringComparer.Ordinal);

        foreach (var css in cssFiles)
        {
            if (SingleMatch(spc, byDirAndName, css.Path) is not { } match)
            {
                continue;
            }

            // Whitespace-only content is skipped AFTER pairing, like scoped JS, so an empty orphan still
            // reports RASK015 rather than vanishing.
            if (string.IsNullOrWhiteSpace(css.Contents))
            {
                continue;
            }

            if (!emittedFqns.Add(match.FullyQualifiedName))
            {
                // Same component matched by two .css files (shouldn't happen unless two
                // different-cased filenames exist on a case-insensitive FS — defensive).
                continue;
            }

            pairs.Add((match, css.Contents));
        }

        if (pairs.Count == 0)
        {
            return;
        }

        EmitRegistration(spc, pairs);
    }

    // The one component a .css file pairs with, by directory and file stem — or null, having
    // reported RASK015 (no component) or RASK016 (several).
    private static ComponentInfo? SingleMatch(
        SourceProductionContext spc, Dictionary<string, List<ComponentInfo>> byDirAndName, string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrEmpty(stem))
        {
            return null;
        }

        var key = MakeKey(NormalizeDirectory(path), stem);
        if (!byDirAndName.TryGetValue(key, out var matches) || matches.Count == 0)
        {
            spc.ReportDiagnostic(Diagnostic.Create(Rask015, AssetPairing.SourceLocation(path), path, stem));
            return null;
        }

        if (matches.Count > 1)
        {
            var fqns = string.Join(", ", matches.Select(m => m.FullyQualifiedName));
            spc.ReportDiagnostic(Diagnostic.Create(Rask016, AssetPairing.SourceLocation(path), path, stem, fqns));
            return null;
        }

        return matches[0];
    }

    private static Dictionary<string, List<ComponentInfo>> IndexByDirectoryAndName(ImmutableArray<ComponentInfo> components) =>
        AssetPairing.Index(components, static c => c.FilePath, static c => c.TypeName, static c => c.FullyQualifiedName);

    private static void EmitRegistration(SourceProductionContext spc, List<(ComponentInfo Component, string Css)> pairs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();
        sb.AppendLine("internal static class __RaskScopedCssRegistration");
        sb.AppendLine("{");
        sb.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        sb.AppendLine("    internal static void Init() => RefreshAll();");
        sb.AppendLine();
        sb.AppendLine("    internal static void RefreshAll()");
        sb.AppendLine("    {");

        foreach (var (component, css) in pairs.OrderBy(p => p.Component.FullyQualifiedName, StringComparer.Ordinal))
        {
            sb.Append("        global::Rask.Core.ScopedAssets.ScopedAssetRegistry.RegisterCss(typeof(")
                .Append(component.FullyQualifiedName)
                .Append("), ");
            AssetPairing.AppendVerbatimStringLiteral(sb, css);
            sb.AppendLine(");");
        }

        sb.AppendLine("    }");
        sb.AppendLine("}");

        spc.AddSource("__RaskScopedCssRegistration.g.cs",
            SourceText.From(sb.ToString(), Encoding.UTF8));
    }

    private static string NormalizeDirectory(string path) => AssetPairing.NormalizeDirectory(path);

    private static string MakeKey(string dir, string name) => AssetPairing.MakeKey(dir, name);

    private readonly record struct ComponentInfo(string TypeName, string FullyQualifiedName, string FilePath);

    private readonly record struct CssFile(string Path, string Contents);
}
