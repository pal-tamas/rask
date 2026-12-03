using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Every secret a model holds — a value object declared from Rask.Values' Secret, on an entity, inside a value object,
// inside a JSON collection's elements — is stored as its ciphertext, and every hashed value (Rask.Auth's PasswordHash and
// SecretToken, a value object declared from SecretHash) as its hash text. One pre-convention
// registration per closed type reaches all of those places at once, JSON included, which a per-property mapping could
// not: EF Core configures a JSON column's members itself.
public sealed partial class ModelRegistryGenerator
{
    // Each secret type the entity holds, however deep, fully qualified — and, apart, each hashed value it holds, as
    // "{type}|{its converter}".
    private static (EquatableArray<string> Secrets, EquatableArray<string> HashedValues) StoredOnlyHeldBy(INamedTypeSymbol entity)
    {
        var secrets = new SortedSet<string>(StringComparer.Ordinal);
        var hashed = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);

        foreach (var property in GeneratedModelShape.Properties(entity).Where(static p => !p.IsStatic && !p.IsIndexer))
        {
            Visit(property.Type, 0);
        }

        return (new EquatableArray<string>([.. secrets]), new EquatableArray<string>([.. hashed]));

        void Visit(ITypeSymbol type, int depth)
        {
            if (depth > AggregateShape.MaxValueObjectDepth || type is not INamedTypeSymbol named || !seen.Add(named))
            {
                return;
            }

            if (AggregateShape.IsEncryptedSecret(named))
            {
                secrets.Add(QualifiedName(named));
                return;
            }

            if (AggregateShape.IsHashedValue(named))
            {
                var held = QualifiedName(named);
                hashed.Add(held + "|" + (AggregateShape.IsSecretHash(named) ? "global::Rask.Data.SecretHashConverter<" + held + ">" : held + "Converter"));
                return;
            }

            if (named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            {
                Visit(named.TypeArguments[0], depth);
                return;
            }

            if (named.SpecialType == SpecialType.System_String || AggregateShape.IsEntity(named))
            {
                return;
            }

            if (named.AllInterfaces.Append(named).FirstOrDefault(static i =>
                    i.IsGenericType && i.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T) is { } sequence)
            {
                Visit(sequence.TypeArguments[0], depth + 1);
                return;
            }

            if (AggregateShape.IsValueObjectType(named))
            {
                foreach (var member in AggregateShape.StoredProperties(named))
                {
                    Visit(member.Type, depth + 1);
                }
            }
        }
    }

    private static string QualifiedName(ITypeSymbol type) =>
        type.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static void EmitSecretConversions(StringBuilder source, List<Candidate> entities)
    {
        foreach (var held in entities.SelectMany(static e => e.Secrets).Distinct(StringComparer.Ordinal).OrderBy(static s => s, StringComparer.Ordinal))
        {
            source.Append("        configurationBuilder.Properties<").Append(held).AppendLine(">()");
            source.Append("            .HaveConversion<global::Rask.Data.SecretConverter<").Append(held).AppendLine(">>();");
        }

        // Rask.Auth's hashed values each have a converter beside them carrying the column's shape (its length, whether it
        // is fixed); a SecretHash of the app's own is stored by Rask.Data's one, which carries the same.
        foreach (var hashed in entities.SelectMany(static e => e.HashedValues).Distinct(StringComparer.Ordinal).OrderBy(static s => s, StringComparer.Ordinal))
        {
            var split = hashed.IndexOf('|');
            source.Append("        configurationBuilder.Properties<").Append(hashed, 0, split).AppendLine(">()");
            source.Append("            .HaveConversion<").Append(hashed, split + 1, hashed.Length - split - 1).AppendLine(">();");
        }
    }
}
