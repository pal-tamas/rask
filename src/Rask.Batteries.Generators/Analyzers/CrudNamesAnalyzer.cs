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
///     main edit a public <c>Update</c>, the removal a public <c>Delete()</c>.
/// </summary>
/// <remarks>
///     <list type="bullet">
///         <item>RASK138 — a form's write named otherwise: a factory a form takes named other than <c>Create</c>, or the main
///         edit named <c>Change</c>.</item>
///         <item>RASK173 — a static method the caller can see that hands back the aggregate without going through the base
///         <c>Create</c>, so unsaved.</item>
///         <item>RASK357 — a private factory, which is no entry any more: the public opener is.</item>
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

    internal static readonly DiagnosticDescriptor Rask357 = new(
        "RASK357",
        "A private factory is no entry any more",
        "'{0}.{1}' is a private factory, which is no entry any more — make it the public opener: "
        + "'public static Task<{0}> {1}(…) => Create<{0}>(() => …);'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An aggregate's create is its public opener — a static method whose body goes through the base Create "
                     + "overloads — and that opener is the entry 'X.Create(…)'. A private static method that returns the "
                     + "aggregate once got a generated entry of its name; it gets none now, so a call to it no longer "
                     + "compiles. The quick-fix makes it the opener under the same name and parameters, so its call sites do "
                     + "not change. A private builder the aggregate calls itself is a helper, and is left alone.",
        helpLinkUri: DiagnosticHelp.Link("RASK357"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask138, OperationGenerator.Rask173, Rask357);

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
        foreach (var factory in methods.Where(m => OperationGenerator.IsFactory(m, aggregate) &&
                                                   OpenerShape.CreateOpener(m, aggregate, context.Compilation, context.CancellationToken) is null))
        {
            if (factory.DeclaredAccessibility != Accessibility.Private)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    OperationGenerator.Rask173, factory.Locations.FirstOrDefault(), aggregate.Name, factory.Name, AccessibilityOf(factory)));
            }
            else if (!CalledWithin(aggregate, factory, context.CancellationToken))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask357, factory.Locations.FirstOrDefault(), aggregate.Name, factory.Name));
            }
        }

        if (methods.Exists(m => Named(m, UpdateName) && OperationGenerator.IsOperation(m, aggregate)))
        {
            return;
        }

        foreach (var change in methods.Where(m => Named(m, ChangeName) && OperationGenerator.IsOperation(m, aggregate)).Take(1))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask138, change.Locations.FirstOrDefault(), Renaming(ChangeName, UpdateName), aggregate.Name, ChangeName, "main edit", UpdateName));
        }
    }

    // Whether the aggregate calls the private builder itself — an opener's `Create<X>(() => Built(…))` — which makes it a
    // helper, not a factory waiting for an entry.
    private static bool CalledWithin(INamedTypeSymbol aggregate, IMethodSymbol factory, System.Threading.CancellationToken cancellationToken) =>
        aggregate.DeclaringSyntaxReferences.Any(r => r.GetSyntax(cancellationToken).DescendantNodes()
            .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>()
            .Any(call => call.Expression switch
            {
                Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax identifier => string.Equals(identifier.Identifier.ValueText, factory.Name, StringComparison.Ordinal),
                Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax member => string.Equals(member.Name.Identifier.ValueText, factory.Name, StringComparison.Ordinal),
                _ => false,
            } && !factory.DeclaringSyntaxReferences.Any(d => d.Span.Contains(call.Span) && d.SyntaxTree == call.SyntaxTree)));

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
