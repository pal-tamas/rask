using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK296 — <c>b.Computed(f =&gt; f.CountedAt, f =&gt; f.ModifiedPistol ?? f.Pistol)</c> over a
///     <c>{ get; private set; }</c> property computes a reference, which the getter says by itself:
///     <c>public References&lt;Pistol&gt; CountedAt =&gt; ModifiedPistol ?? Pistol;</c>.
/// </summary>
/// <remarks>
///     Reported where the value is made of the row's <c>References</c> references — what a computed reference's getter
///     reads — and the property is an auto-property of the same compilation whose setter is not public: nothing but the
///     database writes it, so the getter is the same column without the second line. The quick-fix makes the move.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ComputedReferenceAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK296";

    private static readonly DiagnosticDescriptor Rask296 = new(
        Id,
        "A computed reference can be its getter",
        "'{0}' computes a reference to {1}, which the getter says by itself: 'public References<{1}>{2} {3} => {4};'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "b.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.Pistol) over { get; private set; } is said once by "
                     + "public References<Pistol> CountedAt => ModifiedPistol ?? Pistol;, the same stored computed column (named "
                     + "CountedAtId unless the configuration names it), computed in C# on every read rather than read back after a save.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask296);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(ReferencesShape.MetadataName) is not null)
            {
                start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
            }
        });
    }

    /// <summary>
    ///     What the declaration <paramref name="call" /> makes a getter of, or null when it is no such one: the property, the
    ///     value's body, the aggregate referred to and whether it may be none.
    /// </summary>
    internal static (IPropertySymbol Property, ExpressionSyntax Value, INamedTypeSymbol Target, bool Optional)? Computing(
        InvocationExpressionSyntax call, SemanticModel model, System.Threading.CancellationToken cancellationToken)
    {
        if (call.ArgumentList.Arguments is not { Count: 2 } arguments ||
            model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol
            {
                Name: "Computed", ContainingType: { Name: "ComputedColumnBuilderExtensions", ContainingNamespace: { Name: "Data", ContainingNamespace.Name: "Rask" } },
            } ||
            arguments[0].Expression is not SimpleLambdaExpressionSyntax { ExpressionBody: MemberAccessExpressionSyntax picked } ||
            arguments[1].Expression is not SimpleLambdaExpressionSyntax { ExpressionBody: { } value } ||
            model.GetSymbolInfo(picked, cancellationToken).Symbol is not IPropertySymbol property ||
            property.SetMethod is not { DeclaredAccessibility: not Accessibility.Public } ||
            !property.DeclaringSyntaxReferences.Any() ||
            model.GetTypeInfo(value, cancellationToken).Type is not { } type ||
            ReferencesShape.Reference(type) is not { Name: "References" } reference ||
            reference.TypeArguments[0] is not INamedTypeSymbol target)
        {
            return null;
        }

        return (property, value, target, type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (Computing(call, context.SemanticModel, context.CancellationToken) is not var (property, value, target, optional))
        {
            return;
        }

        var parameter = ((SimpleLambdaExpressionSyntax)call.ArgumentList.Arguments[1].Expression).Parameter.Identifier.ValueText;
        context.ReportDiagnostic(Diagnostic.Create(
            Rask296, call.GetLocation(), call.ToString(), target.Name, optional ? "?" : "", property.Name, Unqualified(value, parameter)));
    }

    /// <summary><paramref name="value" /> as the getter writes it: each <c>f.</c> of the lambda's row dropped.</summary>
    internal static string Unqualified(ExpressionSyntax value, string parameter) =>
        value.ReplaceNodes(
                value.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>()
                    .Where(m => m.Expression is IdentifierNameSyntax { Identifier.ValueText: var name } && string.Equals(name, parameter, StringComparison.Ordinal)),
                static (original, _) => original.Name.WithTriviaFrom(original))
            .ToString();
}
