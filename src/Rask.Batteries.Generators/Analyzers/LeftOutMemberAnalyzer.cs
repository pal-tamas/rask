using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK382 — a request written in the create call itself, <c>Product.Create(new() { Name = "Tea" })</c>, that leaves out a
///     member the aggregate may not be without and starts at no value: it would be refused as required when it runs, or saved
///     as a text or a <c>false</c> nobody said.
/// </summary>
/// <remarks>
///     Only what is written in the call is asked: a request a page holds (<c>CreateRequest Model = new();</c>) is filled in
///     later, and an update keeps what its request leaves out. Which members those are, the generated request says itself.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LeftOutMemberAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK382";

    private static readonly DiagnosticDescriptor Rask382 = new(
        Id,
        "A create leaves out a member the aggregate may not be without",
        "This {0} leaves out {1}, which may not be left out and starts at no value — set it, or start the property at a value",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A request handed to a create as it is written must set every member that may not be null and that the "
                     + "aggregate starts at no value of its own: a property's initializer is such a value; null!, default and "
                     + "an empty text are not, as for a draft (RASK354). A request held in a variable or a page's member is "
                     + "filled in later and is not asked.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask382);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(Analyze, OperationKind.ObjectCreation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var made = (IObjectCreationOperation)context.Operation;
        if (made.Type is not INamedTypeSymbol type || NeededBy(type) is not { } needed || !IsWrittenInCreate(made))
        {
            return;
        }

        var set = new HashSet<string>(SetBy(made), System.StringComparer.Ordinal);
        var missing = needed.Split(',').Where(name => !set.Contains(name)).ToList();
        if (missing.Count > 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask382, made.Syntax.GetLocation(), type.Name, string.Join(", ", missing.Select(static name => "'" + name + "'"))));
        }
    }

    // What the generated request, or a row of it, says a create may not leave out.
    private static string? NeededBy(INamedTypeSymbol type) =>
        type.ContainingType is null
            ? null
            : type.GetMembers(OperationGenerator.NeededName).OfType<IFieldSymbol>().FirstOrDefault(static f => f.IsConst)?.ConstantValue as string;

    private static IEnumerable<string> SetBy(IObjectCreationOperation made) =>
        (made.Initializer?.Initializers ?? ImmutableArray<IOperation>.Empty)
        .OfType<ISimpleAssignmentOperation>()
        .Select(static a => a.Target)
        .OfType<IPropertyReferenceOperation>()
        .Select(static p => p.Property.Name);

    // Whether the creation is an argument of an aggregate's static method as it stands, or within one that is: a list's
    // element, a row a member of the request is set to.
    private static bool IsWrittenInCreate(IOperation made)
    {
        for (var parent = made.Parent; parent is not null; parent = parent.Parent)
        {
            switch (parent)
            {
                case IArgumentOperation { Parent: IInvocationOperation { TargetMethod.IsStatic: true } call }:
                    return AggregateOf(call.TargetMethod) is { } aggregate && AggregateShape.IsAggregate(aggregate);
                case IConversionOperation or ICollectionExpressionOperation or IArrayInitializerOperation or IArrayCreationOperation
                    or IObjectOrCollectionInitializerOperation or IObjectCreationOperation or ISimpleAssignmentOperation:
                    break;
                default:
                    return false;
            }
        }

        return false;
    }

    private static INamedTypeSymbol? AggregateOf(IMethodSymbol method) =>
        method.ContainingType is { IsExtension: true, ExtensionParameter.Type: INamedTypeSymbol extended } ? extended : method.ContainingType;
}
