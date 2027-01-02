using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The CRUD names of an aggregate's writes: the factory is a private <c>Create</c>, the
///     main edit a public <c>Update</c>, the removal a public <c>Delete()</c>.
/// </summary>
/// <remarks>
///     <list type="bullet">
///         <item>RASK138 — the main edit named <c>Change</c>.</item>
///         <item>RASK173 — a static method the caller can see that hands back the aggregate without going through the base
///         <c>Create</c>, so unsaved.</item>
///         <item>RASK351 — a private factory, which is no entry: the public opener is.</item>
///     </list>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CrudNamesAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The name RASK138's fix renames to.</summary>
    public const string NewNameProperty = "NewName";

    /// <summary>The name RASK138's fix renames from.</summary>
    public const string OldNameProperty = "OldName";

    internal const string UpdateName = "Update";
    internal const string ChangeName = "Change";

    /// <summary>RASK138: An aggregate's main edit is not named Update.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
    ///
    ///     public void Change(ProductName name) => Name = name;   // RASK138
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
    ///
    ///     public void Update(ProductName name) => Name = name;
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask138 = new(
        "RASK138",
        "An aggregate's main edit is not named Update",
        "'{0}.{1}' is the main edit of the aggregate — name it '{2}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "An aggregate's writes carry the CRUD names: Create, the main edit Update, the removal Delete. A main edit "
                     + "named Change is renamed by the quick-fix — the method, its entries, its request and every call. "
                     + "A suggestion everywhere else; an error under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link("RASK138"));

    /// <summary>RASK351: A private factory is no entry.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     private static Product Create(string name) => new() { Name = name };   // RASK351
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public static Task<Product> Create(string name) => Create<Product>(() => new Product { Name = name });
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask351 = new(
        "RASK351",
        "A private factory is no entry",
        "'{0}.{1}' is a private factory, which nothing can call — make it the public opener: 'public static Task<{0}> {1}(…) => Create<{0}>(() => …);'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An aggregate is made through its public opener, which saves it. A private static factory nothing in the "
                     + "aggregate calls gets no entry.",
        helpLinkUri: DiagnosticHelp.Link("RASK351"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask138, OperationGenerator.Rask173, Rask351);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(AnalyzeAggregate, SymbolKind.NamedType);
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
                                                   OpenerShape.CreateOpener(m, aggregate, static _ => null, context.CancellationToken) is null))
        {
            if (factory.DeclaredAccessibility != Accessibility.Private)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    OperationGenerator.Rask173, factory.Locations.FirstOrDefault(), aggregate.Name, factory.Name, AccessibilityOf(factory)));
            }
            else if (!CalledWithin(aggregate, factory, context.CancellationToken))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask351,
                    factory.Locations.FirstOrDefault(),
                    aggregate.Name,
                    factory.Name));
            }
        }

        if (methods.Exists(m => Named(m, UpdateName) && OperationGenerator.IsOperation(m, aggregate)))
        {
            return;
        }

        foreach (var change in methods.Where(m => Named(m, ChangeName) && OperationGenerator.IsOperation(m, aggregate)).Take(1))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask138, change.Locations.FirstOrDefault(), Renaming(ChangeName, UpdateName), aggregate.Name, ChangeName, UpdateName));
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
