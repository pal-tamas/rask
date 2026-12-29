using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK149 — an aggregate or an entity declares <c>private X() { }</c>, a constructor Rask does not need.
/// </summary>
/// <remarks>
///     <para>
///         The empty private constructor kept <c>new X()</c> out of the code outside the type, so that only its factory
///         made one. RASK107 says that now, so the line is noise: EF Core materialises through the implicit
///         constructor just as well, and the generated creates start from it.
///     </para>
///     <para>
///         Only the constructor that does nothing: no parameters, no body, no <c>: this(…)</c> or <c>: base(…)</c>, no
///         attribute — and only when the type declares no other constructor, since deleting it beside one that takes
///         arguments would leave the type with none that takes nothing. A suggestion; the quick-fix deletes it.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NeedlessConstructorAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK149: A constructor Rask does not need.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     private Product() { }   // RASK149
    ///
    ///     public string Name { get; private set; } = "";
    ///
    ///     public static Product For(string name) => new() { Name = name };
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
    private static readonly DiagnosticDescriptor Rask149 = new(
        "RASK149",
        "A constructor Rask does not need",
        "'{0}' is {1}, and its empty private constructor is one Rask does not need — 'new {0}()' outside it is RASK107 "
        + "already, and EF Core builds it without one; delete it",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "An aggregate or an entity declares no constructor. The empty private one used to keep 'new' out "
                     + "of the code outside the type; RASK107 does that now, and EF Core materialises rows through the "
                     + "implicit parameterless constructor.",
        helpLinkUri: DiagnosticHelp.Link("RASK149"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask149);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(Analyze, SymbolKind.NamedType);
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (!AggregateShape.IsMappedEntity(type))
        {
            return;
        }

        var declared = type.InstanceConstructors.Where(static c => !c.IsImplicitlyDeclared).ToList();
        if (declared.Count != 1 ||
            declared[0] is not { DeclaredAccessibility: Accessibility.Private, Parameters.Length: 0 } only ||
            only.GetAttributes().Length > 0 ||
            only.DeclaringSyntaxReferences.Length != 1 ||
            only.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken) is not ConstructorDeclarationSyntax syntax ||
            !IsEmpty(syntax))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask149,
            syntax.Identifier.GetLocation(),
            type.Name,
            AggregateShape.IsAggregate(type) ? "an aggregate" : "an entity"));
    }

    private static bool IsEmpty(ConstructorDeclarationSyntax syntax) =>
        syntax is { Initializer: null, ExpressionBody: null, Body.Statements.Count: 0 } &&
        !syntax.Modifiers.Any(SyntaxKind.StaticKeyword);
}
