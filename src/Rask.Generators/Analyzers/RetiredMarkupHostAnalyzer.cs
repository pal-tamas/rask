using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK134 — a class outside a component was made a markup host, the way it used to be done: by deriving from
///     <c>Rask.Core.RaskMarkup</c> or carrying <c>[RaskMarkup]</c>.
///     <para>
///         There is one way now: the project's generated <c>Markup</c> class, imported with
///         <c>using static &lt;Root&gt;.Markup;</c> below the file's <c>namespace</c> line. The attribute is gone, so
///         it binds to nothing (CS0246) without saying what replaced it, and a class deriving from <c>RaskMarkup</c>
///         would stop being a markup host for the project's own components without a word. This says so, as an
///         error, and the quick-fix makes the change.
///     </para>
///     <para>
///         Not reported where <c>RaskMarkup</c> is still the framework's own base: Rask.Core, and a friend assembly of
///         it with no Markup class of its own to point at (Rask.Ui, whose code lives in the <c>Rask</c> namespace).
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredMarkupHostAnalyzer : DiagnosticAnalyzer
{
    private const string RaskMarkupFullName = "Rask.Core.RaskMarkup";

    private static readonly DiagnosticDescriptor Rask134 = new(
        "RASK134",
        "Markup outside a component comes from the project's Markup class",
        "'{0}' is made a markup host with {1}, which Rask no longer has: write 'using static {2};' below the file's 'namespace' line instead — every entry the project can build, by its bare name",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Code that is not a component — a test, a fixture, a mail or job handler, a static helper — "
                     + "used to reach the chain entries by deriving from 'Rask.Core.RaskMarkup' or carrying "
                     + "'[RaskMarkup]'. Both are retired: Rask generates a 'Markup' class into every project's root "
                     + "namespace with the framework's tags, the project's own components and every referenced "
                     + "component library's, and 'using static <Root>.Markup;' below the 'namespace' line imports "
                     + "them. A component declared in the file's own namespace is spelled 'Markup.X'.",
        helpLinkUri: DiagnosticHelp.Link("RASK134"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask134);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var component = start.Compilation.GetTypeByMetadataName(ComponentSymbols.ComponentFullName);
            var markupBase = start.Compilation.GetTypeByMetadataName(RaskMarkupFullName);
            if (component is null || markupBase is null || AppMarkupClass.Find(start.Compilation, start.Options) is not { } markup)
            {
                return;
            }

            // Rask.Core, and a friend with nothing better to offer, still derive from it as the framework's own base.
            var baseRetired = !markupBase.ContainingAssembly.GivesAccessTo(start.Compilation.Assembly)
                              || !string.Equals(markup.ToDisplayString(), "Rask.Markup", StringComparison.Ordinal);

            start.RegisterSyntaxNodeAction(
                ctx => AnalyzeClass(ctx, component, markupBase, markup, baseRetired), SyntaxKind.ClassDeclaration);
        });
    }

    private static void AnalyzeClass(
        SyntaxNodeAnalysisContext context, INamedTypeSymbol component, INamedTypeSymbol markupBase, INamedTypeSymbol markup,
        bool baseRetired)
    {
        var declaration = (ClassDeclarationSyntax)context.Node;
        foreach (var attribute in declaration.AttributeLists.SelectMany(static list => list.Attributes)
                     .Where(attribute => NamesRetiredAttribute(attribute.Name)
                                         && context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol is null))
        {
            Report(context, attribute, declaration, "'[RaskMarkup]'", markup);
        }

        if (!baseRetired || declaration.BaseList is not { } bases)
        {
            return;
        }

        foreach (var entry in bases.Types)
        {
            if (context.SemanticModel.GetTypeInfo(entry.Type, context.CancellationToken).Type is INamedTypeSymbol type
                && SymbolEqualityComparer.Default.Equals(type, markupBase)
                && context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is { } declared
                && !BuilderEntry.DerivesFromComponent(declared, component))
            {
                Report(context, entry, declaration, "': RaskMarkup'", markup);
            }
        }
    }

    private static void Report(
        SyntaxNodeAnalysisContext context, SyntaxNode at, ClassDeclarationSyntax declaration, string form, INamedTypeSymbol markup) =>
        context.ReportDiagnostic(Diagnostic.Create(
            Rask134, at.GetLocation(),
            ImmutableDictionary<string, string?>.Empty.Add(AppMarkupClass.Property, markup.ToDisplayString()),
            declaration.Identifier.ValueText, form, markup.ToDisplayString()));

    private static bool NamesRetiredAttribute(NameSyntax name)
    {
        var last = name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };
        return last is "RaskMarkup" or "RaskMarkupAttribute";
    }
}
