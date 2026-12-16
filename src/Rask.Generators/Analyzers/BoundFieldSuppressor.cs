using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASKSUP006 — suppresses "the field is never assigned" (the compiler's <b>CS0649</b>) and "make it readonly" (the
///     IDE's <b>IDE0044</b>, Sonar's <b>S2933</b>) on a plain form's field: <c>decimal Amount;</c> bound by
///     <c>Ui.Input.Bind(() =&gt; Amount)</c>, which the reader writes through the binding the compiler cannot see.
/// </summary>
/// <remarks>
///     Only a field some <c>.Bind(() =&gt; …)</c> lambda of its own type names is spared; a field nothing binds still warns.
/// </remarks>
[DiagnosticAnalyzer(Microsoft.CodeAnalysis.LanguageNames.CSharp)]
public sealed class BoundFieldSuppressor : DiagnosticSuppressor
{
    private const string Justification =
        "A plain form's field is written by the control bound to it (Ui.Input.Bind(() => Amount)), which the compiler does not see.";

    private static readonly SuppressionDescriptor NeverAssigned = new("RASKSUP006", "CS0649", Justification);

    private static readonly SuppressionDescriptor Readonly = new("RASKSUP006", "IDE0044", Justification);

    private static readonly SuppressionDescriptor SonarReadonly = new("RASKSUP006", "S2933", Justification);

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } =
        ImmutableArray.Create(NeverAssigned, Readonly, SonarReadonly);

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (var diagnostic in context.ReportedDiagnostics)
        {
            var descriptor = diagnostic.Id switch
            {
                "CS0649" => NeverAssigned,
                "IDE0044" => Readonly,
                "S2933" => SonarReadonly,
                _ => null,
            };

            if (descriptor is not null && IsBound(context, diagnostic))
            {
                context.ReportSuppression(Suppression.Create(descriptor, diagnostic));
            }
        }
    }

    private static bool IsBound(SuppressionAnalysisContext context, Diagnostic diagnostic)
    {
        if (diagnostic.Location.SourceTree is not { } tree)
        {
            return false;
        }

        var root = tree.GetRoot(context.CancellationToken);
        if (root.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<VariableDeclaratorSyntax>() is not { } declarator
            || declarator.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } owner)
        {
            return false;
        }

        var model = context.GetSemanticModel(tree);
        if (model.GetDeclaredSymbol(declarator, context.CancellationToken) is not IFieldSymbol field)
        {
            return false;
        }

        // `.Bind(() => Amount)` anywhere in the declaring type: the lambda's body names the field.
        return owner.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(static call => call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Bind" })
            .SelectMany(static call => call.ArgumentList.Arguments)
            .Select(static argument => argument.Expression)
            .OfType<LambdaExpressionSyntax>()
            .SelectMany(static lambda => lambda.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            .Where(name => name.Identifier.ValueText == field.Name)
            .Any(name => SymbolEqualityComparer.Default.Equals(
                model.GetSymbolInfo(name, context.CancellationToken).Symbol?.OriginalDefinition, field.OriginalDefinition));
    }
}
