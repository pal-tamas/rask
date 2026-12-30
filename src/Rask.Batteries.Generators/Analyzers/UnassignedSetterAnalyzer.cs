using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK166 — a property of an aggregate or an entity declared <c>{ get; private set; }</c> that nothing in the type
///     assigns but its constructors: <c>{ get; }</c> says so. A suggestion, with a Fix all.
/// </summary>
/// <remarks>
///     <para>
///         <c>{ get; }</c> means set where the aggregate is built and never again; <c>{ get; private set; }</c> means a
///         business step changes it. Rask maps both the same: EF Core reads and writes the compiler's backing field, and a
///         generated form write reaches it the same way — so the column, the load and the save are unchanged.
///     </para>
///     <para>
///         What counts as assigning it is any assignment, compound assignment, <c>++</c>/<c>--</c>, deconstruction or object
///         initializer naming it anywhere in the type — its partial halves, the types nested in it and generated code
///         included — except a constructor of the type setting its own (<c>Plate = plate;</c>, <c>this.Plate = …</c>), and
///         not from a lambda or local function there. The reverse needs no diagnostic of Rask's: assigning a <c>{ get; }</c> property in a method is the compiler's CS0200,
///         and the fix is to give it <c>private set</c>.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnassignedSetterAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK166";

    /// <summary>RASK166: A property only its constructors set can be { get; }.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record DestinationName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed class Destination : Entity<Guid>
    /// {
    ///     public DestinationName Name { get; private set; }   // RASK166
    ///
    ///     private Destination(DestinationName name) => Name = name;
    ///
    ///     public bool Closed { get; private set; }
    ///
    ///     public void Close() => Closed = true;
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record DestinationName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed class Destination : Entity<Guid>
    /// {
    ///     public DestinationName Name { get; }
    ///
    ///     private Destination(DestinationName name) => Name = name;
    ///
    ///     public bool Closed { get; private set; }
    ///
    ///     public void Close() => Closed = true;
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A property only its constructors set can be { get; }",
        "'{0}.{1}' is set only where the {2} is built: declare it '{{ get; }}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "{ get; } on an aggregate or an entity means set where it is built and never again; { get; private set; } "
                     + "means a business step changes it. Nothing in this type assigns the property outside its constructors, "
                     + "so its setter says something the type never does. Rask maps { get; } through the compiler's backing "
                     + "field — the same column, load, save and form write — so declaring it so changes no migration. A "
                     + "suggestion, also under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();

        // Generated code is read — a generated half that assigns the property keeps its setter — but never reported in.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze);
        context.RegisterCompilationStartAction(static start =>
        {
            // What each type assigns, its nested types with it: they reach the private setter too, and end before it does.
            var assignedIn = new ConcurrentDictionary<INamedTypeSymbol, ConcurrentDictionary<IPropertySymbol, bool>>(SymbolEqualityComparer.Default);
            start.RegisterSymbolStartAction(c => Start(c, assignedIn), SymbolKind.NamedType);
        });
    }

    private static void Start(
        SymbolStartAnalysisContext context, ConcurrentDictionary<INamedTypeSymbol, ConcurrentDictionary<IPropertySymbol, bool>> assignedIn)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            if (IsAsked(outer))
            {
                Watch(context, outer, AssignedIn(assignedIn, outer));
            }
        }

        if (!IsAsked(type))
        {
            return;
        }

        var candidates = type.GetMembers().OfType<IPropertySymbol>().Where(p => IsCandidate(p, context.CancellationToken)).ToList();
        if (candidates.Count == 0)
        {
            return;
        }

        var assigned = AssignedIn(assignedIn, type);
        Watch(context, type, assigned);
        context.RegisterSymbolEndAction(c =>
        {
            foreach (var property in candidates.Where(p => !assigned.ContainsKey(p)))
            {
                if (FactorySetMembers.Declaration(property, c.CancellationToken)?.AccessorList?.Accessors
                        .FirstOrDefault(static a => a.IsKind(SyntaxKind.SetAccessorDeclaration)) is { } setter)
                {
                    c.ReportDiagnostic(Diagnostic.Create(
                        Rule, setter.GetLocation(), type.Name, property.Name, AggregateShape.IsAggregate(type) ? "aggregate" : "entity"));
                }
            }
        });
    }

    private static bool IsAsked(INamedTypeSymbol type) => type.TypeKind == TypeKind.Class && AggregateShape.IsEntity(type);

    private static ConcurrentDictionary<IPropertySymbol, bool> AssignedIn(
        ConcurrentDictionary<INamedTypeSymbol, ConcurrentDictionary<IPropertySymbol, bool>> assignedIn, INamedTypeSymbol type) =>
        assignedIn.GetOrAdd(type, static _ => new ConcurrentDictionary<IPropertySymbol, bool>(SymbolEqualityComparer.Default));

    // `public string Plate { get; private set; }`, declared here once. A stamp — `CreatedAt`, `UpdatedAt` — is Rask's to
    // write on save, and keeps the shape the docs give it.
    private static bool IsCandidate(IPropertySymbol property, System.Threading.CancellationToken cancellationToken) =>
        property is
        {
            IsStatic: false, IsIndexer: false, IsAbstract: false, IsVirtual: false, IsOverride: false,
            ExplicitInterfaceImplementations.IsEmpty: true,
            SetMethod: { IsInitOnly: false, DeclaredAccessibility: Accessibility.Private },
        } &&
        !AggregateShape.IsStamp(property) &&
        FactorySetMembers.Declaration(property, cancellationToken) is { } declaration &&
        !declaration.Modifiers.Any(SyntaxKind.PartialKeyword) &&
        declaration is { ExpressionBody: null, AccessorList.Accessors: { Count: 2 } accessors } &&
        accessors.All(static a => a is { Body: null, ExpressionBody: null });

    private static void Watch(SymbolStartAnalysisContext context, INamedTypeSymbol type, ConcurrentDictionary<IPropertySymbol, bool> assigned) =>
        context.RegisterOperationAction(
            c => Record(c, type, assigned),
            OperationKind.SimpleAssignment, OperationKind.CompoundAssignment, OperationKind.CoalesceAssignment,
            OperationKind.Increment, OperationKind.Decrement, OperationKind.DeconstructionAssignment);

    private static void Record(OperationAnalysisContext context, INamedTypeSymbol type, ConcurrentDictionary<IPropertySymbol, bool> assigned)
    {
        var targets = context.Operation switch
        {
            IDeconstructionAssignmentOperation deconstruction => Flatten(deconstruction.Target),
            IAssignmentOperation assignment => [assignment.Target],
            IIncrementOrDecrementOperation step => [step.Target],
            _ => [],
        };

        foreach (var target in targets)
        {
            if (target is IPropertyReferenceOperation { Property: var property } reference &&
                SymbolEqualityComparer.Default.Equals(property.ContainingType, type) &&
                !IsConstructorSettingItsOwn(context, type, reference))
            {
                assigned.TryAdd(property.OriginalDefinition, true);
            }
        }
    }

    // `Plate = plate;` or `this.Plate = plate;` straight in a constructor of the type: what `{ get; }` still allows.
    private static bool IsConstructorSettingItsOwn(OperationAnalysisContext context, INamedTypeSymbol type, IPropertyReferenceOperation reference)
    {
        if (context.ContainingSymbol is not IMethodSymbol { MethodKind: MethodKind.Constructor, IsStatic: false } constructor ||
            !SymbolEqualityComparer.Default.Equals(constructor.ContainingType, type) ||
            reference.Instance is not IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance })
        {
            return false;
        }

        for (var parent = reference.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                return false;
            }
        }

        return true;
    }

    private static List<IOperation> Flatten(IOperation target) =>
        target switch
        {
            ITupleOperation tuple => tuple.Elements.SelectMany(Flatten).ToList(),
            IDeclarationExpressionOperation declaration => Flatten(declaration.Expression),
            _ => [target],
        };
}
