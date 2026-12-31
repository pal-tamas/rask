using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK391 and RASK392 — a control of the app's own written with no <c>Bind</c>: <c>Ui.Field.Bind(() =&gt; r.Price)[MoneyField]</c>. A field gives it
///     its member, when the control holds that type. Nothing else gives it one.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnboundControlAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK391: A field's control does not hold its member's type.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// // public sealed partial class MoneyField : Component, IFormControl<Money?>
    /// Ui.Field.Bind(() => r.Weight)[MoneyField]    // RASK391: Weight is a decimal
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// Ui.Field.Bind(() => r.Price)[MoneyField]     // Price is a Money
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask391 = new(
        "RASK391",
        "A field's control does not hold its member's type",
        "{0} is a control for {1}, and this field's member is {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "A field gives the control written in it its own member. The two hold one type, apart from a ? on either.",
        DiagnosticHelp.Link("RASK391"));

    /// <summary>RASK392: A form control has neither a Bind nor a Value.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// Div[MoneyField]                              // RASK392: what does it show, and where does it write?
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// Div[MoneyField.Bind(() => r.Price)]
    /// Ui.Field.Bind(() => r.Price)[MoneyField]     // the field gives it its member
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask392 = new(
        "RASK392",
        "A form control has neither a Bind nor a Value",
        "{0} has nothing to show and nowhere to write: give it .Bind(…) or .Value(…), or write it inside Ui.Field.Bind(…)[{0}]",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "A control's chain says where its value lives. Without it, only a field bound to a member can take it, and gives it that member.",
        DiagnosticHelp.Link("RASK392"));

    private const string Unbound = "Rask.Core.Forms.IUnboundControl";
    private const string Field = "Rask.UiBoundField`1";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask391, Rask392);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(Unbound) is not { } unbound)
            {
                return;
            }

            var field = start.Compilation.GetTypeByMetadataName(Field);
            start.RegisterOperationAction(ctx => Analyze(ctx, unbound, field), OperationKind.Conversion);
        });
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol unbound, INamedTypeSymbol? field)
    {
        var conversion = (IConversionOperation)context.Operation;
        if (conversion.OperatorMethod?.ContainingType is not { } chain || !chain.AllInterfaces.Contains(unbound, SymbolEqualityComparer.Default))
        {
            return;
        }

        var control = Name(conversion.Operand.Syntax.ToString());
        if (MemberTypeOf(conversion, field) is not { } member)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask392, conversion.Operand.Syntax.GetLocation(), control));
        }
        else if (Bound(chain) is { } held && !Same(held, member, context.Compilation))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask391, conversion.Operand.Syntax.GetLocation(), control,
                Said(held, conversion), Said(member, conversion)));
        }
    }

    // The type of the member of the field this is a child of, or null: up through `a ? b : c` and what else a child is written in, to the brackets.
    private static ITypeSymbol? MemberTypeOf(IOperation control, INamedTypeSymbol? field)
    {
        for (var up = control.Parent; up is not null and not IAnonymousFunctionOperation and not IBlockOperation; up = up.Parent)
        {
            if (up is IPropertyReferenceOperation { Property.IsIndexer: true, Instance.Type: { } into })
            {
                return into is INamedTypeSymbol { IsGenericType: true } named && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, field)
                    ? named.TypeArguments[0]
                    : null;
            }
        }

        return null;
    }

    // What the control binds: the argument of its chain's Bind, when it has no type of its own to take from the member.
    private static ITypeSymbol? Bound(INamedTypeSymbol chain) =>
        chain.GetMembers("Bind").OfType<IMethodSymbol>().Where(static m => m.TypeParameters.IsEmpty)
            .Select(static m => m.Parameters[0].Type)
            .OfType<INamedTypeSymbol>()
            .Select(static expression => (expression.TypeArguments[0] as INamedTypeSymbol)?.TypeArguments[0])
            .FirstOrDefault();

    private static bool Same(ITypeSymbol held, ITypeSymbol member, Compilation compilation) =>
        compilation.ClassifyConversion(Plain(held), Plain(member)).IsIdentity;

    // A ? on a class says nothing here: the control and the member may differ in it.
    private static string Said(ITypeSymbol type, IConversionOperation at) =>
        type.WithNullableAnnotation(type.IsReferenceType ? NullableAnnotation.None : type.NullableAnnotation).ToMinimalDisplayString(at.SemanticModel!, at.Syntax.SpanStart);

    private static ITypeSymbol Plain(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;

    private static string Name(string chain)
    {
        var end = chain.IndexOfAny(['.', '(', '[']);
        return end < 0 ? chain : chain.Substring(0, end);
    }
}
