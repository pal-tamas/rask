using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The CRUD names of an aggregate's writes, as Rails and Laravel name them: the factory is a private <c>Create</c>, the
///     main edit <c>Update</c> (an <c>IUpdatable</c> aggregate's), the removal <c>Delete</c> (an <c>IDeletable</c> one's).
/// </summary>
/// <remarks>
///     <list type="bullet">
///         <item>RASK136 — an aggregate says <c>IUpdatable</c> but has no public <c>Update</c>: there is no edit to enter.</item>
///         <item>RASK137 — a public <c>Update</c> without <c>IUpdatable</c>: it gets no <c>X.Update(id, version, …)</c> entry.</item>
///         <item>RASK138 — a form's write named otherwise: a factory a form takes named other than <c>Create</c>, or the main
///         edit named <c>Change</c>.</item>
///         <item>RASK173 — a factory that is not private, which a call would reach rather than its entry.</item>
///     </list>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CrudNamesAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The name RASK138's fix renames to.</summary>
    public const string NewNameProperty = "NewName";

    /// <summary>The name RASK138's fix renames from.</summary>
    public const string OldNameProperty = "OldName";

    internal const string CreateName = "Create";
    internal const string UpdateName = "Update";
    internal const string ChangeName = "Change";

    internal static readonly DiagnosticDescriptor Rask136 = new(
        "RASK136",
        "An aggregate says IUpdatable but has no Update, and none can be generated",
        "'{0}' says IUpdatable, declares no public 'Update(…)', and stores something a generated Update cannot set (a "
        + "secret, an account only Rask.Auth writes, a child collection that is no HasMany, a grandchild, a key only the "
        + "caller has) — write the edit as "
        + "'public void Update(…)', or drop IUpdatable",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "IUpdatable gives an aggregate X.Update(id, version, …): its own public Update(…) run as one write, or — "
                     + "when it writes none — one generated from what it stores. Said where neither can be, it promises an "
                     + "entry that cannot exist.",
        helpLinkUri: DiagnosticHelp.Link("RASK136"));

    internal static readonly DiagnosticDescriptor Rask137 = new(
        "RASK137",
        "An aggregate's Update has no entry, as it does not say IUpdatable",
        "'{0}.Update(…)' gets no 'X.Update(id, version, …)' entry, since '{0}' does not say IUpdatable — add IUpdatable",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The main edit of an aggregate is its public Update(…), and its generated entry X.Update(id, version, "
                     + "…) exists only for an aggregate that says IUpdatable, as X.Delete exists only for an IDeletable one. "
                     + "The quick-fix adds IUpdatable.",
        helpLinkUri: DiagnosticHelp.Link("RASK137"));

    internal static readonly DiagnosticDescriptor Rask138 = new(
        "RASK138",
        "A form's write is not named Create or Update",
        "'{0}.{1}' is the {2} a form makes — name it '{3}', as Rails and Laravel do",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "An aggregate's writes carry the CRUD names: the factory a form fills is Create, the main edit Update, "
                     + "the removal Delete. A factory a Form.For takes under another name (Register, For, New) and a main "
                     + "edit named Change are renamed by the quick-fix — the method, its entries and every call, Form.For "
                     + "included. A suggestion everywhere else; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link("RASK138"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask136, Rask137, Rask138, OperationGenerator.Rask173);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(AnalyzeAggregate, SymbolKind.NamedType);
        context.RegisterOperationAction(AnalyzeFormFactory, OperationKind.MethodReference);
    }

    /// <summary>Whether <paramref name="type" /> gets operation entries: a writable aggregate root, not plumbing.</summary>
    internal static bool HasEntries(INamedTypeSymbol type) =>
        type.ContainingType is null && AggregateShape.IsWritableAggregate(type) && !AggregateShape.IsInfrastructure(type);

    private static void AnalyzeAggregate(SymbolAnalysisContext context)
    {
        var aggregate = (INamedTypeSymbol)context.Symbol;
        if (!HasEntries(aggregate))
        {
            return;
        }

        var methods = aggregate.GetMembers().OfType<IMethodSymbol>().ToList();
        foreach (var factory in methods.Where(m => m.DeclaredAccessibility != Accessibility.Private && OperationGenerator.IsFactory(m, aggregate)))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                OperationGenerator.Rask173, factory.Locations.FirstOrDefault(), aggregate.Name, factory.Name, AccessibilityOf(factory)));
        }

        var updates = methods.Where(m => Named(m, UpdateName) && OperationGenerator.IsOperation(m, aggregate)).ToList();
        var updatable = AggregateShape.IsUpdatable(aggregate);
        if (updatable && updates.Count == 0 && !OperationGenerator.CanGenerateUpdate(aggregate, context.Compilation, context.CancellationToken))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask136, aggregate.Locations.FirstOrDefault(), aggregate.Name));
        }
        else if (!updatable && updates.Count > 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask137, updates[0].Locations.FirstOrDefault(), aggregate.Name));
        }

        if (updates.Count > 0)
        {
            return;
        }

        foreach (var change in methods.Where(m => Named(m, ChangeName) && OperationGenerator.IsOperation(m, aggregate)).Take(1))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask138, change.Locations.FirstOrDefault(), Renaming(ChangeName, UpdateName), aggregate.Name, ChangeName, "main edit", UpdateName));
        }
    }

    // `Form.For(Supply.Register)`: a factory's entry handed to a form under a name other than Create.
    private static void AnalyzeFormFactory(OperationAnalysisContext context)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        if (reference.Method is not { Name: var name } entry ||
            string.Equals(name, CreateName, StringComparison.Ordinal) ||
            OperationEntries.AggregateOf(entry) is not { } aggregate ||
            !IsFormArgument(reference))
        {
            return;
        }

        var factories = aggregate.GetMembers(name).OfType<IMethodSymbol>().Where(m => OperationGenerator.IsFactory(m, aggregate)).ToList();
        if (factories.Count == 0 ||
            aggregate.GetMembers(CreateName).OfType<IMethodSymbol>().Any(m => OperationGenerator.IsFactory(m, aggregate)))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask138, reference.Syntax.GetLocation(), Renaming(name, CreateName), aggregate.Name, name, "factory", CreateName));
    }

    // The method group is an argument of a `For(…)`: what a form is made over.
    private static bool IsFormArgument(IOperation reference)
    {
        for (var current = reference.Parent; current is not null; current = current.Parent)
        {
            if (current is IInvocationOperation { TargetMethod.Name: "For" })
            {
                return true;
            }

            if (current is not (IDelegateCreationOperation or IConversionOperation or IArgumentOperation))
            {
                return false;
            }
        }

        return false;
    }

    private static ImmutableDictionary<string, string?> Renaming(string from, string to) =>
        ImmutableDictionary<string, string?>.Empty.Add(OldNameProperty, from).Add(NewNameProperty, to);

    private static bool Named(IMethodSymbol method, string name) => string.Equals(method.Name, name, StringComparison.Ordinal);

    private static string AccessibilityOf(IMethodSymbol method) => method.DeclaredAccessibility switch
    {
        Microsoft.CodeAnalysis.Accessibility.Public => "public",
        Microsoft.CodeAnalysis.Accessibility.Internal => "internal",
        Microsoft.CodeAnalysis.Accessibility.Protected => "protected",
        Microsoft.CodeAnalysis.Accessibility.ProtectedOrInternal => "protected internal",
        Microsoft.CodeAnalysis.Accessibility.ProtectedAndInternal => "private protected",
        _ => "non-private",
    };
}
