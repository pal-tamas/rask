using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Generators.Analyzers;

// RASK377 — a tag written as a string where Rask takes a Culture: `AddRask(culture: "hu")`, `c.Cultures.Add("en-GB")`,
// `c.DefaultCulture = "hu"`. The compiler refuses it (CS1503, CS0029) without saying what to write; this names the
// member — `Culture.Hu` — which also carries the language's CLDR data into the app. Reported only where Culture has a
// member for the tag, so the quick-fix always has one to write; any other tag is left to the compiler's error.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CultureTagAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic property the quick-fix reads the member from.</summary>
    public const string MemberProperty = "Member";

    /// <summary>RASK377: A culture is a Culture, not its tag.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// var builder = WebApplication.CreateBuilder();
    /// builder.AddRask(culture: "hu");   // RASK377
    ///     ]]></code>
    ///     <code><![CDATA[
    /// var builder = WebApplication.CreateBuilder();
    /// builder.AddRask(culture: Culture.Hu);
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask377 = new(
        "RASK377",
        "A culture is a Culture, not its tag",
        "Write Culture.{0} for \"{1}\": a culture is named by its member, which also carries its language's CLDR data into the app",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "AddRask's culture, a RaskApp's c.Cultures and the culture options take a Rask.Values.Culture, generated "
                     + "from Unicode CLDR: Culture.Hu, Culture.EnGB, Culture.ZhHant. Naming one in code is what embeds its "
                     + "language's country and currency names, lists and relative times into the app.",
        helpLinkUri: DiagnosticHelp.Link("RASK377"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask377);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(CultureMembers.TypeName) is not { } culture)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(c => Analyze(c, culture), SyntaxKind.StringLiteralExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol culture)
    {
        var literal = (LiteralExpressionSyntax)context.Node;
        if (!TakesCulture(context.SemanticModel, literal, culture, context.CancellationToken)
            || CultureMembers.MemberOf(literal.Token.ValueText) is not { } member
            || !culture.GetMembers(member).Any(static m => m is IPropertySymbol { IsStatic: true }))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask377, literal.GetLocation(), ImmutableDictionary<string, string?>.Empty.Add(MemberProperty, member),
            member, literal.Token.ValueText));
    }

    // Whether the literal stands where a Culture is taken: an argument whose parameter is one, in every overload the
    // compiler weighed, or the value of a property of that type.
    private static bool TakesCulture(SemanticModel model, LiteralExpressionSyntax literal, INamedTypeSymbol culture, System.Threading.CancellationToken ct)
    {
        switch (literal.Parent)
        {
            case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: { } call } list } argument:
                var info = model.GetSymbolInfo(call, ct);
                var methods = (info.Symbol is { } bound ? ImmutableArray.Create(bound) : info.CandidateSymbols).OfType<IMethodSymbol>().ToList();
                return methods.Count > 0 && methods.All(m => IsCulture(ParameterOf(m, call, list, argument)?.Type, culture));
            case AssignmentExpressionSyntax { Left: var left } assignment when assignment.Right == literal:
                return model.GetSymbolInfo(left, ct).Symbol is IPropertySymbol property && IsCulture(property.Type, culture);
            default:
                return false;
        }
    }

    private static IParameterSymbol? ParameterOf(IMethodSymbol method, SyntaxNode call, ArgumentListSyntax list, ArgumentSyntax argument)
    {
        if (argument.NameColon is { } named)
        {
            return method.Parameters.FirstOrDefault(p => string.Equals(p.Name, named.Name.Identifier.ValueText, StringComparison.Ordinal));
        }

        // An extension method called on its receiver, where the compiler hands the unreduced one: `this` is not an argument.
        var receiver = method.IsExtensionMethod && method.MethodKind != MethodKind.ReducedExtension
                       && call is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax } ? 1 : 0;
        var at = list.Arguments.IndexOf(argument) + receiver;
        return at < method.Parameters.Length ? method.Parameters[at] : null;
    }

    private static bool IsCulture(ITypeSymbol? type, INamedTypeSymbol culture) =>
        type is not null && SymbolEqualityComparer.Default.Equals(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated), culture);
}
