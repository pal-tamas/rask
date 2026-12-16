using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Every Secret a model holds — on an entity, inside a value object, inside a JSON collection's elements — is stored as
// its ciphertext, every Password as its hash, and every hashed value of Rask.Auth's (PasswordHash, SecretToken) as its
// hash text. One pre-convention
// registration per closed type reaches all of those places at once, JSON included, which a per-property mapping could
// not: EF Core configures a JSON column's members itself.
public sealed partial class ModelRegistryGenerator
{
    // Each secret and password the entity holds, however deep, as `Type|Converter` — and, apart, each hashed value it holds.
    private static (EquatableArray<string> Secrets, EquatableArray<string> HashedValues) StoredOnlyHeldBy(INamedTypeSymbol entity)
    {
        var secrets = new SortedSet<string>(StringComparer.Ordinal);
        var hashed = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);

        foreach (var property in GeneratedModelShape.Properties(entity).Where(static p => !p.IsStatic && !p.IsIndexer))
        {
            VisitStored(property.Type, 0, seen, secrets, hashed);
        }

        AddAccountPassword(entity, hashed);
        return (new EquatableArray<string>([.. secrets]), new EquatableArray<string>([.. hashed]));
    }

    private static void VisitStored(ITypeSymbol type, int depth, HashSet<ITypeSymbol> seen, SortedSet<string> secrets, SortedSet<string> hashed)
    {
        if (depth > AggregateShape.MaxValueObjectDepth || type is not INamedTypeSymbol named || !seen.Add(named))
        {
            return;
        }

        if (AggregateShape.IsSecretKind(named))
        {
            secrets.Add(QualifiedName(named) + "|global::Rask.Data.SecretConverter<" + QualifiedName(named) + ">");
            return;
        }

        if (AggregateShape.IsPassword(named))
        {
            secrets.Add(QualifiedName(named) + "|global::Rask.Data.PasswordConverter<" + QualifiedName(named) + ">");
            return;
        }

        if (AggregateShape.IsHashedValue(named))
        {
            hashed.Add(QualifiedName(named));
            return;
        }

        if (named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            VisitStored(named.TypeArguments[0], depth, seen, secrets, hashed);
            return;
        }

        if (named.SpecialType == SpecialType.System_String || AggregateShape.IsEntity(named))
        {
            return;
        }

        if (named.AllInterfaces.Append(named).FirstOrDefault(static i =>
                i.IsGenericType && i.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T) is { } sequence)
        {
            VisitStored(sequence.TypeArguments[0], depth + 1, seen, secrets, hashed);
            return;
        }

        if (AggregateShape.IsValueObjectType(named))
        {
            foreach (var member in AggregateShape.StoredProperties(named))
            {
                VisitStored(member.Type, depth + 1, seen, secrets, hashed);
            }
        }
    }

    // The app's user holds UserAggregate's PasswordHash, which the walk over its own members does not reach.
    private static void AddAccountPassword(INamedTypeSymbol entity, SortedSet<string> hashed)
    {
        if (AggregateShape.IsAccount(entity))
        {
            hashed.Add("global::Rask.Auth.PasswordHash");
        }
    }

    private static string QualifiedName(ITypeSymbol type) =>
        type.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static void EmitSecretConversions(StringBuilder source, List<Candidate> entities)
    {
        foreach (var held in entities.SelectMany(static e => e.Secrets).Distinct(StringComparer.Ordinal).OrderBy(static s => s, StringComparer.Ordinal))
        {
            var split = held.IndexOf('|');
            source.Append("        configurationBuilder.Properties<").Append(held, 0, split).AppendLine(">()");
            source.Append("            .HaveConversion<").Append(held, split + 1, held.Length - split - 1).AppendLine(">();");
        }

        // Each hashed value's converter sits beside it and carries the column's shape (its length, whether it is fixed).
        foreach (var hashed in entities.SelectMany(static e => e.HashedValues).Distinct(StringComparer.Ordinal).OrderBy(static s => s, StringComparer.Ordinal))
        {
            source.Append("        configurationBuilder.Properties<").Append(hashed).AppendLine(">()");
            source.Append("            .HaveConversion<").Append(hashed).AppendLine("Converter>();");
        }
    }
}
