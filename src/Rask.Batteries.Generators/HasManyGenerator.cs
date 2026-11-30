using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Completes <c>public partial HasMany&lt;Chip&gt; Chips { get; }</c> with the empty collection it starts as:
///     <c>public partial HasMany&lt;Chip&gt; Chips { get => field; } = new();</c>.
/// </summary>
/// <remarks>
///     The compiler names the backing field as it names an auto-property's (<c>&lt;Chips&gt;k__BackingField</c>), which
///     is the field EF Core maps the navigation through, so the move from <c>{ get; } = new();</c> is no migration and
///     changes nothing EF Core loads, tracks or saves. Only a partial declaration is completed; the older form is
///     RASK201's.
/// </remarks>
[Generator]
public sealed class HasManyGenerator : IIncrementalGenerator
{
    /// <summary>The metadata name of <c>Rask.Data.HasMany&lt;TChild&gt;</c>.</summary>
    internal const string MetadataName = "Rask.Data.HasMany`1";

    private const string GeneratedFileSuffix = ".HasMany.g.cs";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var children = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is PropertyDeclarationSyntax { Type: var type } declaration &&
                                    declaration.Modifiers.Any(SyntaxKind.PartialKeyword) && Names(type),
                static (ctx, token) => Describe(ctx, token))
            .Where(static children => children is not null)
            .Select(static (children, _) => children!);

        context.RegisterSourceOutput(children.Collect(), static (spc, all) => Emit(spc, all));
    }

    /// <summary>Whether <paramref name="type" /> is <c>Rask.Data.HasMany&lt;T&gt;</c>.</summary>
    internal static bool IsHasMany(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "HasMany", Arity: 1 } named &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Data", System.StringComparison.Ordinal);

    // HasMany<X>, HasMany<X>?, Rask.Data.HasMany<X>: the syntax alone, before any symbol is asked for.
    private static bool Names(TypeSyntax type) => type switch
    {
        NullableTypeSyntax nullable => Names(nullable.ElementType),
        QualifiedNameSyntax qualified => Names(qualified.Right),
        AliasQualifiedNameSyntax alias => Names(alias.Name),
        GenericNameSyntax { Identifier.ValueText: "HasMany", TypeArgumentList.Arguments.Count: 1 } => true,
        _ => false,
    };

    private static Children? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        // The defining half alone: an implementing half the author wrote is theirs, and so is the property.
        if (ctx.Node is not PropertyDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration, token) is not { PartialDefinitionPart: null, PartialImplementationPart: null } property ||
            !IsHasMany(property.Type))
        {
            return null;
        }

        var holder = property.ContainingType;
        return new Children(
            holder.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            holder.Name,
            PartialPropertySource.NamespaceOf(holder),
            PartialPropertySource.ContainersOf(holder),
            property.Name,
            PartialPropertySource.AccessibilityOf(declaration),
            property.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            new EquatableArray<string>([.. ProblemsOf(property, declaration)]),
            SymbolLocation.From(property));
    }

    // Why the declaration cannot be completed, one sentence each — none when it can.
    private static IEnumerable<string> ProblemsOf(IPropertySymbol property, PropertyDeclarationSyntax declaration)
    {
        if (!PartialPropertyShape.IsPartialGetOnly(declaration))
        {
            yield return $"it is not declared 'partial HasMany<{ChildName(property)}> {property.Name} {{ get; }}', which is the half Rask completes";
        }

        if (property.Type.NullableAnnotation == NullableAnnotation.Annotated)
        {
            yield return $"children are never null — declare it 'HasMany<{ChildName(property)}>'";
        }

        if (property.IsStatic)
        {
            yield return "it is static, and children are a row's";
        }

        foreach (var type in PartialPropertyShape.NotPartial(property.ContainingType))
        {
            yield return $"'{type.Name}' is not partial, so the children cannot be added to it";
        }
    }

    private static string ChildName(IPropertySymbol property) =>
        ((INamedTypeSymbol)property.Type).TypeArguments[0].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

    private static void Emit(SourceProductionContext context, ImmutableArray<Children> all)
    {
        foreach (var holder in all.Distinct().GroupBy(static c => c.HolderTypeName, System.StringComparer.Ordinal).OrderBy(static g => g.Key, System.StringComparer.Ordinal))
        {
            var declared = holder.OrderBy(static c => c.Location?.FilePath, System.StringComparer.Ordinal).ThenBy(static c => c.Location?.Start).ToList();
            foreach (var children in declared)
            {
                foreach (var problem in children.Problems)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        PartialPropertySource.Rask194, children.Location?.ToLocation(), children.HolderName, children.Property, "HasMany", problem));
                }
            }

            var generated = declared.Where(static c => c.Problems.Count == 0).ToList();
            if (generated.Count > 0)
            {
                context.AddSource(
                    PartialPropertySource.HintName(holder.Key, GeneratedFileSuffix),
                    SourceText.From(Render(generated), Encoding.UTF8));
            }
        }
    }

    private static string Render(List<Children> declared)
    {
        var first = declared[0];
        var s = new StringBuilder();
        var indent = PartialPropertySource.Open(s, first.Namespace, first.Containers);
        foreach (var children in declared)
        {
            s.Append(indent).Append(children.Access).Append(children.Access.Length > 0 ? " partial " : "partial ")
                .Append(children.TypeName).Append(' ').Append(children.Property).AppendLine(" { get => field; } = new();");
        }

        PartialPropertySource.Close(s, first.Containers);
        return s.ToString();
    }

    private sealed record Children(
        string HolderTypeName,
        string HolderName,
        string Namespace,
        EquatableArray<string> Containers,
        string Property,
        string Access,
        string TypeName,
        EquatableArray<string> Problems,
        SymbolLocation? Location);
}
