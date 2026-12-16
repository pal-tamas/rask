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
///         Markup is written in a component, a test (<c>: ComponentTest</c>) or a mail (<c>: Mail</c>) now. The attribute is gone, so it binds to nothing (CS0246) without saying
///         what replaced it, and a class deriving from <c>RaskMarkup</c> would not be a markup host for the project's
///         own components without a word. This says so, as an error.
///     </para>
///     <para>
///         Not reported where <c>RaskMarkup</c> is still the framework's own base: Rask.Core and its friend assemblies.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredMarkupHostAnalyzer : DiagnosticAnalyzer
{
    private const string RaskMarkupFullName = "Rask.Core.RaskMarkup";

    private static readonly DiagnosticDescriptor Rask134 = new(
        "RASK134",
        "Markup is written in a component",
        "Markup is written in a component, a test or a mail: make '{0}' one (class {0} : Component, partial class {0} : ComponentTest, or partial class {0} : Mail) — {1} no longer makes a markup host",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Code that is not a component — a test, a fixture, a mail or job handler, a static helper — "
                     + "used to reach the chain entries by deriving from 'Rask.Core.RaskMarkup' or carrying "
                     + "'[RaskMarkup]'. Both are retired: markup is written in a component, a test (: ComponentTest) or "
                     + "a mail (: Mail), which get every entry — the framework's tags, the project's own components and "
                     + "every referenced component library's.",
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
            if (component is null || markupBase is null)
            {
                return;
            }

            // Rask.Core and its friends still derive from it as the framework's own base, and so do Rask's own
            // packages: ComponentTest in Rask.Testing, Mail in Rask.Mail.
            var baseRetired = !markupBase.ContainingAssembly.GivesAccessTo(start.Compilation.Assembly)
                              && start.Compilation.AssemblyName?.StartsWith("Rask.", StringComparison.Ordinal) != true;

            start.RegisterSyntaxNodeAction(
                ctx => AnalyzeClass(ctx, component, markupBase, baseRetired), SyntaxKind.ClassDeclaration);
        });
    }

    private static void AnalyzeClass(
        SyntaxNodeAnalysisContext context, INamedTypeSymbol component, INamedTypeSymbol markupBase, bool baseRetired)
    {
        var declaration = (ClassDeclarationSyntax)context.Node;
        foreach (var attribute in declaration.AttributeLists.SelectMany(static list => list.Attributes)
                     .Where(attribute => NamesRetiredAttribute(attribute.Name)
                                         && context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol is null))
        {
            Report(context, attribute, declaration, "'[RaskMarkup]'");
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
                Report(context, entry, declaration, "': RaskMarkup'");
            }
        }
    }

    private static void Report(
        SyntaxNodeAnalysisContext context, SyntaxNode at, ClassDeclarationSyntax declaration, string form) =>
        context.ReportDiagnostic(Diagnostic.Create(Rask134, at.GetLocation(), declaration.Identifier.ValueText, form));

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
