using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK084 — an aggregate, an entity or a value object whose state can be changed from outside the type.
/// </summary>
/// <remarks>
///     <para>
///         An error: state changes only through the type's own constructor and methods, which keeps its invariants
///         and its domain events in one place. EF Core materialises through private setters and forms bind through
///         them, so nothing in Rask needs a public one.
///     </para>
///     <para>
///         A value object carries no marker, so it is found from the entity that holds it: every value-object type
///         an entity reaches is checked once per compilation, whichever entity reached it first.
///     </para>
///     <para>
///         Symbol-based rather than syntax-based, so a partial type is judged once as a whole and members
///         inherited from metadata (<c>Entity&lt;TId&gt;.Id</c>, a protected setter) are never seen at all —
///         <see cref="INamespaceOrTypeSymbol.GetMembers()" /> is the type's OWN members.
///     </para>
///     <para>
///         The one exemption is the property a positional record parameter declares:
///         <c>record Money(decimal Amount, string Currency)</c> gets public <c>init</c>
///         accessors from the compiler, and that is the idiomatic immutable value object — there is no
///         accessor in the source to change. It is recognised by its declaring syntax being the
///         <see cref="ParameterSyntax" /> rather than a property declaration. A positional parameter of a
///         non-readonly <c>record struct</c> gets a real <c>set</c>, which is still reported, at the parameter.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ModelStateMutationAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK084: Model state can be changed from outside the type.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; set; }   // RASK084
    ///
    ///     public static Task<Product> Create(ProductName name) => Create<Product>(() => new Product { Name = name });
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
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask084 = new(
        "RASK084",
        "Model state can be changed from outside the type",
        "'{0}.{1}' {2}, so code outside '{0}' can change its state — {3}, and change it through the methods of "
        + "'{0}' (or its constructor)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An aggregate, an entity (a class deriving from Rask.Data.Entity<TId>) or a value object one of "
                     + "them holds changes only through its own constructor and methods. A public setter, a public "
                     + "init accessor or a public mutable field lets any caller skip the methods that keep the type "
                     + "valid, and EF Core and forms both work through private setters, so nothing in the framework "
                     + "needs the public one. A positional record parameter's compiler-generated init accessor is "
                     + "exempt.",
        helpLinkUri: DiagnosticHelp.Link("RASK084"));

    private static readonly ImmutableDictionary<string, string?> NoFix =
        ImmutableDictionary<string, string?>.Empty.Add(ModelTypes.NoFixProperty, "true");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask084);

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

            // A value object two entities hold is still reported once.
            var checkedValueObjects = new ConcurrentDictionary<INamedTypeSymbol, byte>(SymbolEqualityComparer.Default);
            start.RegisterSymbolAction(ctx => Analyze(ctx, types, checkedValueObjects), SymbolKind.NamedType);
        });
    }

    private static void Analyze(
        SymbolAnalysisContext context, ModelTypes types, ConcurrentDictionary<INamedTypeSymbol, byte> checkedValueObjects)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (!types.IsEntity(type))
        {
            return;
        }

        AnalyzeMembers(context, type);

        foreach (var valueObject in ModelTypes.ValueObjectsOf(type)
                     .Where(valueObject => checkedValueObjects.TryAdd(valueObject, 0)))
        {
            AnalyzeMembers(context, valueObject);
        }
    }

    private static void AnalyzeMembers(SymbolAnalysisContext context, INamedTypeSymbol type)
    {
        foreach (var member in type.GetMembers())
        {
            switch (member)
            {
                case IPropertySymbol property:
                    AnalyzeProperty(context, type, property);
                    break;
                case IFieldSymbol field:
                    AnalyzeField(context, type, field);
                    break;
            }
        }
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context, INamedTypeSymbol type, IPropertySymbol property)
    {
        // An override cannot narrow what it overrides (CS0507); the base declaration is where the choice was
        // made, and it is reported there when it is in source.
        if (property.IsStatic || property.IsOverride
                              || property.SetMethod is not { DeclaredAccessibility: Accessibility.Public } setter)
        {
            return;
        }

        var declaration = property.DeclaringSyntaxReferences.Length > 0
            ? property.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken)
            : null;

        if (declaration is ParameterSyntax parameter)
        {
            // The compiler-generated property of a positional record parameter. Its init accessor is the
            // immutable value object idiom; a non-readonly record struct's set is not.
            if (!setter.IsInitOnly)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask084, parameter.GetLocation(), NoFix, type.Name, property.Name,
                    "has a public setter (a positional parameter of a record struct that is not readonly)",
                    "declare it as a 'readonly record struct'"));
            }

            return;
        }

        if (setter.DeclaringSyntaxReferences.Length == 0
            || setter.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken)
                is not AccessorDeclarationSyntax accessor)
        {
            return;
        }

        var keyword = setter.IsInitOnly ? "init" : "set";
        context.ReportDiagnostic(Diagnostic.Create(
            Rask084,
            accessor.GetLocation(),
            CanNarrow(type, property, setter, accessor) ? null : NoFix,
            type.Name,
            property.Name,
            setter.IsInitOnly ? "has a public init accessor" : "has a public setter",
            $"make it 'private {keyword}'"));
    }

    private static void AnalyzeField(SymbolAnalysisContext context, INamedTypeSymbol type, IFieldSymbol field)
    {
        if (field.IsStatic || field.IsConst || field.IsReadOnly || field.IsImplicitlyDeclared
            || field.DeclaredAccessibility != Accessibility.Public
            || field.DeclaringSyntaxReferences.Length == 0
            || field.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken)
                is not VariableDeclaratorSyntax declarator)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask084,
            declarator.GetLocation(),
            field.IsRequired ? NoFix : null,
            type.Name,
            field.Name,
            "is a public field that is not readonly",
            "make it private"));
    }

    // Whether `private set` / `private init` compiles in place of the public accessor. Each case below is a
    // rule the narrowed accessor would break, so the warning stands but no lightbulb offers a broken edit.
    private static bool CanNarrow(
        INamedTypeSymbol type, IPropertySymbol property, IMethodSymbol setter, AccessorDeclarationSyntax accessor)
    {
        // CS9032: a required member's setter cannot be less visible than its type. CS0442: an abstract
        // accessor cannot be private. CS0276: an accessor modifier needs a second accessor to differ from, so
        // a set-only property (`{ set => _hash = Hash(value); }`) cannot take `private set`.
        if (property.IsRequired || property.IsAbstract || property.GetMethod is null)
        {
            return false;
        }

        // CS0274: only one accessor may carry a modifier.
        if (accessor.Parent is AccessorListSyntax list)
        {
            foreach (var other in list.Accessors)
            {
                if (other != accessor && other.Modifiers.Count > 0)
                {
                    return false;
                }
            }
        }

        // CS0737: an interface that demands a public setter is implemented by this one.
        foreach (var implemented in type.AllInterfaces)
        {
            foreach (var candidate in implemented.GetMembers(property.Name))
            {
                if (candidate is IPropertySymbol { SetMethod: { } required }
                    && SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(required), setter))
                {
                    return false;
                }
            }
        }

        return !accessor.Modifiers.Any(SyntaxKind.PrivateKeyword);
    }
}
