using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK309 — an aggregate's whole list of children is written by hand: a member holding children is assigned
///     (<c>Lines = rows.Select(Line.For).ToList()</c>) outside a constructor or an object initializer, or the write the
///     generated mapping of <c>base.Update(draft)</c> makes of a list (<c>GeneratedModelWrites.Children</c>, <c>Links</c>)
///     is called from hand-written code.
/// </summary>
/// <remarks>
///     <para>
///         <c>base.Update(draft)</c> alone makes the children what a draft's rows say — a row naming a child's
///         <c>Id</c> writes it, a row with none adds one, a child no row names goes — so one rule decides what a list
///         write is, and every app writes it the same way. A hand-written copy of it is a second one, which drifts. The
///         aggregate's own verbs (<c>Parts.Add(part)</c>, <c>Parts.Remove(part)</c>) change one child at a time and stay
///         as they are.
///     </para>
///     <para>
///         Starting the children is no write of a list: a constructor, a property's initializer, and an object
///         initializer of a new aggregate start them (RASK180 says who may).
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ChildListWriteAnalyzer : DiagnosticAnalyzer
{
    private const string RaskData = "Rask.Data";

    /// <summary>RASK309: A child list is written by hand.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>;
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public List<OrderLine> Lines { get; private set; } = [];
    ///
    ///     public void Replace(List<OrderLine> lines) => Lines = lines;   // RASK309
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class OrderLine : Entity<Guid>;
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public List<OrderLine> Lines { get; private set; } = [];
    ///
    ///     public void Take(OrderLine line) => Lines.Add(line);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask309 = new(
        "RASK309",
        "A child list is written by hand",
        "'{0}' writes the whole list of {1}'s children by hand — only base.Update(draft) does: open the update with "
        + "'public void Update(UpdateRequest r) => base.Update(r);' (its rows name each child by Id), or change one child "
        + "at a time with Add and Remove",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "base.Update(draft) takes an aggregate's children as a draft's rows — a row whose Id is a child's "
                     + "writes it, a row with none adds one, a child no row names goes, a null list keeps them — and is the "
                     + "one write of a whole list. Assigning a member that holds children, or calling that mapping's own "
                     + "list write, is a second one written by hand. Add and Remove on the aggregate stay its own verbs.",
        helpLinkUri: DiagnosticHelp.Link("RASK309"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask309);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var types = ModelTypes.Resolve(start.Compilation);
            if (types.EntityOfId is null)
            {
                return;
            }

            start.RegisterOperationAction(AnalyzeCall, OperationKind.Invocation);
            start.RegisterOperationAction(ctx => AnalyzeAssignment(ctx, types), OperationKind.SimpleAssignment);
        });
    }

    // GeneratedModelWrites.Children/Links: the generated mapping's own, called by hand.
    private static void AnalyzeCall(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod;
        if (!IsListWrite(method))
        {
            return;
        }

        var holder = method.IsStatic ? call.Arguments.FirstOrDefault()?.Value : call.Instance;
        context.ReportDiagnostic(Diagnostic.Create(
            Rask309, call.Syntax.GetLocation(), method.ContainingType.Name + "." + method.Name, OwnerOf(holder) ?? "an aggregate"));
    }

    // `Lines = …`: a member that holds children, assigned anywhere but a constructor or an object initializer.
    private static void AnalyzeAssignment(OperationAnalysisContext context, ModelTypes types)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        (ISymbol? Member, INamedTypeSymbol? Owner) target = assignment.Target switch
        {
            IPropertyReferenceOperation property => ((ISymbol)property.Property, property.Property.ContainingType),
            IFieldReferenceOperation field => (field.Field, field.Field.ContainingType),
            _ => (null, null),
        };

        var (member, owner) = target;
        if (member is null || owner is null || !HoldsChildren(assignment.Target.Type, owner, types) ||
            context.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor } ||
            InObjectInitializer(assignment) || OneAtATime(assignment.Value, member))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask309, assignment.Syntax.GetLocation(), member.Name + " = …", owner.Name));
    }

    // A collection whose element is a child of `owner`: an entity that is no aggregate of its own.
    private static bool HoldsChildren(ITypeSymbol? type, INamedTypeSymbol owner, ModelTypes types) =>
        type is INamedTypeSymbol named && ElementOf(named) is { } element && types.IsChildOfAggregate(owner, element);

    private static ITypeSymbol? ElementOf(INamedTypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String)
        {
            return null;
        }

        return type.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T
            ? type.TypeArguments[0]
            : type.AllInterfaces
                .FirstOrDefault(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
                ?.TypeArguments[0];
    }

    // `Lines = [.. Lines, line]`, `Lines = [.. Lines.Where(l => l != line)]`: the list it held, one child added or let
    // go — the Add and Remove of a member held as an array, not a whole list written over.
    private static bool OneAtATime(IOperation value, ISymbol member)
    {
        while (value is IConversionOperation conversion)
        {
            value = conversion.Operand;
        }

        return value is ICollectionExpressionOperation collection &&
            collection.Elements.OfType<ISpreadOperation>().Any(spread => Reads(spread.Operand, member));
    }

    private static bool Reads(IOperation operation, ISymbol member) =>
        operation.DescendantsAndSelf().Any(o => o switch
        {
            IPropertyReferenceOperation property => SymbolEqualityComparer.Default.Equals(property.Property, member) &&
                property.Instance is null or IInstanceReferenceOperation,
            IFieldReferenceOperation field => SymbolEqualityComparer.Default.Equals(field.Field, member) &&
                field.Instance is null or IInstanceReferenceOperation,
            _ => false,
        });

    // `new Order { Lines = lines }`: a new aggregate started, no list it held written over.
    private static bool InObjectInitializer(IOperation assignment) =>
        assignment.Parent is IObjectOrCollectionInitializerOperation;

    // The aggregate whose children a call writes: the type declaring the member it is handed.
    private static string? OwnerOf(IOperation? holder) =>
        (holder is IConversionOperation { IsImplicit: true } conversion ? conversion.Operand : holder) switch
        {
            IPropertyReferenceOperation property => property.Property.ContainingType.Name,
            IFieldReferenceOperation field => field.Field.ContainingType.Name,
            _ => null,
        };

    private static bool IsListWrite(IMethodSymbol method) =>
        method.ContainingType is { Name: "GeneratedModelWrites" } && method.Name is "Children" or "Links" && IsRaskData(method.ContainingType);

    private static bool IsRaskData(INamedTypeSymbol? type) =>
        string.Equals(type?.ContainingNamespace?.ToDisplayString(), RaskData, StringComparison.Ordinal);
}
