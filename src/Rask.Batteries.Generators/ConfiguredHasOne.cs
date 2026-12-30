using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Reads what a <c>HasOne&lt;X&gt;</c>'s path is found from, off the entity's source: the <c>HasOne</c> and
///     <c>BelongsToThrough</c> it declares, and the foreign keys a unique index covers alone —
///     <c>HasIndex(x =&gt; x.FileId).IsUnique()</c>, <c>[Index(nameof(FileId), IsUnique = true)]</c> or the dependent end of
///     a one-to-one — or a list of references whose rows one alone may name, <c>Reference(m =&gt; m.Lamps).Unique()</c>.
/// </summary>
/// <remarks>It sees what is written in <c>Configure</c> and on the class — not a helper it calls, nor <c>OnModelCreating</c>.</remarks>
internal static class ConfiguredHasOne
{
    private const string IndexAttribute = "Microsoft.EntityFrameworkCore.IndexAttribute";

    /// <summary>The <c>HasOne</c> and <c>BelongsToThrough</c> properties of <paramref name="entity" />.</summary>
    public static EquatableArray<ReadHasOne> Of(INamedTypeSymbol entity)
    {
        var found = new List<ReadHasOne>();
        for (var type = entity; type is not null; type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.DeclaredAccessibility == Accessibility.Public && HasOneShape.Of(property.Type) is ({ } target, var via))
                {
                    found.Add(new ReadHasOne(
                        property.Name,
                        target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        via?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                        property.SetMethod is not null));
                }
            }
        }

        return new EquatableArray<ReadHasOne>(found);
    }

    /// <summary>
    ///     The foreign keys of <paramref name="entity" /> a unique index covers alone, by the name the read face knows them by, and the
    ///     lists of references that say <c>Unique()</c>, by theirs.
    /// </summary>
    public static EquatableArray<string> UniqueKeysOf(INamedTypeSymbol entity, Compilation compilation, CancellationToken cancellationToken)
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var attribute in entity.GetAttributes().Where(static a =>
                     string.Equals(a.AttributeClass?.ToDisplayString(), IndexAttribute, StringComparison.Ordinal)))
        {
            if (OneColumn(attribute) is { } column && attribute.NamedArguments.Any(static n => n is { Key: "IsUnique", Value.Value: true }))
            {
                keys.Add(KeyOf(entity, column));
            }
        }

        foreach (var (call, model) in Calls(entity, compilation, cancellationToken))
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: var name } ||
                OneMember(call) is not { } member)
            {
                continue;
            }

            if ((string.Equals(name, "HasIndex", StringComparison.Ordinal) && ChainSays(call, "IsUnique")) ||
                (string.Equals(name, "Reference", StringComparison.Ordinal) && ChainSays(call, "Unique")) ||
                (string.Equals(name, "HasForeignKey", StringComparison.Ordinal) && IsOneToOneDependent(call, entity, model, cancellationToken)))
            {
                keys.Add(KeyOf(entity, member));
            }
        }

        return new EquatableArray<string>(keys);
    }

    // Every call written in the entity's static Configure, with the model that binds it.
    private static IEnumerable<(InvocationExpressionSyntax Call, SemanticModel Model)> Calls(
        INamedTypeSymbol entity, Compilation compilation, CancellationToken cancellationToken)
    {
        foreach (var reference in entity.GetMembers("Configure").OfType<IMethodSymbol>()
                     .Where(static m => m.IsStatic)
                     .SelectMany(static m => m.DeclaringSyntaxReferences))
        {
            var syntax = reference.GetSyntax(cancellationToken);
            var model = compilation.GetSemanticModel(syntax.SyntaxTree);
            foreach (var call in syntax.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                yield return (call, model);
            }
        }
    }

    // [Index(nameof(PistolId))] or [Index(new[] { nameof(PistolId) })]: the one column it is over, or null for several.
    private static string? OneColumn(AttributeData attribute)
    {
        if (attribute.ConstructorArguments.Length != 1)
        {
            return null;
        }

        var argument = attribute.ConstructorArguments[0];
        return argument switch
        {
            { Kind: TypedConstantKind.Primitive, Value: string column } => column,
            { Kind: TypedConstantKind.Array, Values.Length: 1 } => argument.Values[0].Value as string,
            _ => null,
        };
    }

    // `x => x.PistolId`, `x => new { x.PistolId }` or `"PistolId"`: the one member an index or a key is over.
    private static string? OneMember(InvocationExpressionSyntax call)
    {
        if (call.ArgumentList.Arguments.Count != 1)
        {
            return null;
        }

        return call.ArgumentList.Arguments[0].Expression switch
        {
            LambdaExpressionSyntax { ExpressionBody: MemberAccessExpressionSyntax access } => access.Name.Identifier.ValueText,
            LambdaExpressionSyntax { ExpressionBody: AnonymousObjectCreationExpressionSyntax { Initializers.Count: 1 } anonymous } =>
                (anonymous.Initializers[0].Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText,
            LiteralExpressionSyntax literal => literal.Token.ValueText,
            _ => null,
        };
    }

    // `HasIndex(…).HasDatabaseName(…).IsUnique(…)`: a call of that name further along the same chain.
    private static bool ChainSays(InvocationExpressionSyntax call, string name)
    {
        for (SyntaxNode node = call; node.Parent is MemberAccessExpressionSyntax access && access.Parent is InvocationExpressionSyntax next; node = next)
        {
            if (string.Equals(access.Name.Identifier.ValueText, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // `HasOne<File>().WithOne().HasForeignKey<Content>(c => c.FileId)`: the entity holds the key of a one-to-one.
    private static bool IsOneToOneDependent(
        InvocationExpressionSyntax call, INamedTypeSymbol entity, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol { ContainingType.Name: "ReferenceReferenceBuilder", TypeArguments.Length: 1 } method &&
        SymbolEqualityComparer.Default.Equals(method.TypeArguments[0], entity);

    // A BelongsTo is indexed by its own name and stored as its key: `Pistol` is `PistolId`.
    private static string KeyOf(INamedTypeSymbol entity, string member) =>
        BelongsToShape.Of(entity).FirstOrDefault(r => string.Equals(r.Name, member, StringComparison.Ordinal)) is { } reference
            ? BelongsToShape.KeyName(reference)
            : member;
}
