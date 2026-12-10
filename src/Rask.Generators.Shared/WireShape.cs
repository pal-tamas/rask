using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     Decides how a contract type is encoded, or why it cannot be. This is the single place that
///     defines what a remote message is allowed to look like — RASK053 is just this walk, reported.
/// </summary>
internal static partial class WireShape
{
    private static readonly SymbolDisplayFormat FqnFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.None);

    /// <summary>
    ///     Classifies <paramref name="type" />.
    /// </summary>
    /// <param name="type">The type to classify.</param>
    /// <param name="allowFile">
    ///     Whether a <c>RemoteFile</c> is legal here. True only for a message's own top-level properties:
    ///     a file nested inside a list or a sub-object has no index the multipart body could address, so
    ///     it is rejected rather than silently dropped.
    /// </param>
    /// <param name="stack">The types currently being classified, so a cycle is caught rather than hung on.</param>
    /// <param name="compilation">
    ///     The compilation <paramref name="type" /> comes from. Given it, a <c>Rask.Data</c> entity's
    ///     generated <c>{Entity}Model</c> — which no other generator can see, because it is generated in
    ///     this same compilation — is classified from the entity instead of being reported as a type with no
    ///     way to build it. Without it, that model is Unsupported, exactly as before.
    /// </param>
    /// <param name="unwrapValues">
    ///     Whether a value that holds one value — a one-value <c>Rask.Data</c> value object
    ///     (<c>record DriverName(string Value) : Text(Value, MaxLength: 1000)</c>) or a record struct id
    ///     (<c>record struct VehicleId(int Value)</c>) — travels as that value (<c>"ABC-123"</c>, <c>42</c>), and
    ///     whether a <c>Rask.Data</c> value object is rebuilt through its generated <c>Create</c> — checked where a
    ///     server reads it, loaded as sent where a browser does (<see cref="WireCodecEmitter" />). True for the CQRS codecs, whose two ends are both generated from this walk; false for
    ///     the API client, whose server reads the same body with System.Text.Json: there only the value objects that
    ///     System.Text.Json itself writes bare (<see cref="ValueObjectJson" />) travel as their value.
    /// </param>
    public static WireType Classify(
        ITypeSymbol type,
        bool allowFile,
        HashSet<ITypeSymbol>? stack = null,
        Compilation? compilation = null,
        bool unwrapValues = false)
    {
        var result = ClassifyCore(type, allowFile, stack, compilation, unwrapValues);

        // A password may come in (a sign-in, a password change) and never goes out: the shape says it is one, and the
        // codec generator refuses it where it would be written outward — a result, an event.
        if (unwrapValues && result.Kind != WireKind.Unsupported && AggregateShape.IsPassword(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated)))
        {
            result.Password = true;
        }

        return result;
    }

    private static WireType ClassifyCore(
        ITypeSymbol type,
        bool allowFile,
        HashSet<ITypeSymbol>? stack,
        Compilation? compilation,
        bool unwrapValues)
    {
        stack ??= new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);

        // A nullable value type is a wrapper first and its underlying shape second, so unwrap before
        // anything else looks at it.
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            var underlying = Classify(nullable.TypeArguments[0], false, stack, compilation, unwrapValues);
            if (underlying.Kind == WireKind.Unsupported)
            {
                return underlying;
            }

            // Nullable<T> of an implied id displays as Nullable`1<…>: it is the id's own `?`.
            var name = TypedIdShape.IsImplied(nullable.TypeArguments[0]) ? underlying.Fqn + "?" : Fqn(type, compilation);
            return new WireType
            {
                Kind = WireKind.Nullable,
                Fqn = name,
                Inner = underlying,
            };
        }

        // An id nobody declared is generated as VehicleId(Guid Value), which this generator cannot see: it is the
        // unresolved name, and travels as the Guid it will hold — a `VehicleId?` as Nullable<VehicleId>, since it is a struct.
        if (TypedIdShape.IsImplied(type))
        {
            return ImpliedId(type, compilation);
        }

        if (unwrapValues && SecretRefusal(type, compilation) is { } secret)
        {
            return secret;
        }

        if (TryClassifyLeaf(type, allowFile, compilation) is { } leaf)
        {
            return leaf;
        }

        if (type is IArrayTypeSymbol array)
        {
            return ClassifyArray(array, stack, compilation, unwrapValues);
        }

        if (type is not INamedTypeSymbol named2)
        {
            return Unsupported(type, "it is not a type a codec can be generated for — use a class, record, primitive, enum or collection of them", compilation);
        }

        return ClassifyNamed(named2, allowFile, stack, compilation, unwrapValues);
    }

    // A named type: a map, a sequence, one value, or an object of properties.
    private static WireType ClassifyNamed(
        INamedTypeSymbol type,
        bool allowFile,
        HashSet<ITypeSymbol> stack,
        Compilation? compilation,
        bool unwrapValues)
    {
        if (type is { IsTupleType: true, TupleElements.Length: >= 2 and <= MaxTupleItems })
        {
            return ClassifyTuple(type, stack, compilation, unwrapValues);
        }

        if (UnresolvedReadFace(type, compilation) is { } unresolved)
        {
            return unresolved;
        }

        if (unwrapValues && TryClassifyRaskValue(type, stack, compilation) is { } raskValue)
        {
            return raskValue;
        }

        if (TryClassifyDictionary(type, stack, compilation, unwrapValues) is { } dictionary)
        {
            return dictionary;
        }

        if (TryClassifySequence(type, stack, compilation, unwrapValues) is { } sequence)
        {
            return sequence;
        }

        // A value object of one value travels as that value on every wire, a System.Text.Json server's too: the value
        // object generator gives each one its own converter that writes it so (ValueObjectJson) — a moment as its instant.
        if ((unwrapValues || ValueObjectJson.Of(type) is not null) && TryClassifyOneValue(type, stack, compilation) is { } one)
        {
            return one;
        }

        if (unwrapValues && AggregateShape.IsMappedEntity(type))
        {
            return ClassifyDataFace(type, stack, compilation);
        }

        return ClassifyObject(type, stack, membersMayCarryFiles: allowFile, compilation, unwrapValues);
    }

    // A value object of one value, or a record struct id, as the value it holds: the property is the whole of it, so
    // {"value":"ABC-123"} would say nothing the bare "ABC-123" does not. Only where the held value is a plain scalar or
    // an enum: a null, a list or an object inside would make the bare value ambiguous with the wrapper's own null.
    private static WireType? TryClassifyOneValue(INamedTypeSymbol type, HashSet<ITypeSymbol> stack, Compilation? compilation)
    {
        if (OneValue(type) is not { } held)
        {
            return null;
        }

        var inner = Classify(held.Type, false, stack, compilation, unwrapValues: true);
        if (inner.Kind is not (WireKind.Scalar or WireKind.Enum))
        {
            return null;
        }

        var result = new WireType
        {
            Kind = WireKind.OneValue,
            Fqn = Fqn(type, compilation),
            IsReference = type.IsReferenceType,
            Inner = inner,
            ValueObject = AggregateShape.DeclaredValueBaseOf(type) is not null,
            Moment = IsMoment(type),
        };
        result.Members.Add(new WireMember(held.Name, WireName(held), inner));
        return result;
    }

    private static WireType ImpliedId(ITypeSymbol type, Compilation? compilation)
    {
        var name = (compilation is null ? null : ImpliedTypedId.FqnOf(type, compilation)) ?? type.Name;
        var (read, write) = WireScalars.Guid;
        var inner = new WireType
        {
            Kind = WireKind.Scalar,
            Fqn = WireScalars.GuidName,
            ReadExpression = read,
            WriteExpression = write,
        };
        var id = new WireType
        {
            Kind = WireKind.OneValue,
            Fqn = name,
            IsReference = false,
            Inner = inner,
        };
        id.Members.Add(new WireMember("Value", "value", inner));

        return type.NullableAnnotation == NullableAnnotation.Annotated
            ? new WireType { Kind = WireKind.Nullable, Fqn = name + "?", Inner = id }
            : id;
    }

    private static bool IsMoment(INamedTypeSymbol type) =>
        string.Equals(AggregateShape.DeclaredValueBaseOf(type), "Moment", StringComparison.Ordinal);

    // The one value a type holds, fed by its one public constructor — or null when it holds more, or none. A value
    // object of one value holds it where ValueObjectJson finds it; any other value object, and a record struct, hold the
    // one property their one constructor parameter feeds.
    private static IPropertySymbol? OneValue(INamedTypeSymbol type)
    {
        if (AggregateShape.ValueBaseOf(type) is not null)
        {
            return ValueObjectJson.HeldOf(type);
        }

        var isValueObject = AggregateShape.DeclaredValueBaseOf(type) is not null;
        if (type.IsGenericType || !(isValueObject || type is { IsRecord: true, TypeKind: TypeKind.Struct }))
        {
            return null;
        }

        var constructors = type.InstanceConstructors
            .Where(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length > 0)
            .ToList();
        if (constructors.Count != 1 || constructors[0].Parameters.Length != 1)
        {
            return null;
        }

        var parameter = constructors[0].Parameters[0];
        var properties = PublicProperties(type).Where(p => string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)).ToList();

        return properties.Count == 1 && SymbolEqualityComparer.Default.Equals(properties[0].Type, parameter.Type)
            ? properties[0]
            : null;
    }

    // The shapes that need no walk: scalars, enums, a message's file, and bytes.
    private static WireType? TryClassifyLeaf(ITypeSymbol type, bool allowFile, Compilation? compilation)
    {
        if (WireScalars.Of(type) is { } scalar)
        {
            return Scalar(type, scalar.Read, scalar.Write);
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            return new WireType
            {
                Kind = WireKind.Enum,
                Fqn = Fqn(type, compilation),
                ReadExpression = "global::Rask.Wire.WireJson.ReadInt64",
                WriteExpression = "writer.WriteNumberValue((long){0})",
            };
        }

        if (IsRemoteFile(type))
        {
            return allowFile
                ? new WireType { Kind = WireKind.File, Fqn = Fqn(type, compilation) }
                : Unsupported(
                    type,
                    "an IRaskFile is only allowed as a direct property of the message — nested inside a "
                    + "collection or another object there is no part of the multipart body that could carry it — make it a direct property of the message",
                    compilation);
        }

        if (type is IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte })
        {
            // Before the general array branch: bytes travel as base64, not as an array of numbers. The
            // difference is roughly 4x on the wire for any payload worth calling bytes.
            return new WireType
            {
                Kind = WireKind.Bytes,
                Fqn = Fqn(type, compilation),
                ReadExpression = "global::Rask.Wire.WireJson.ReadBytes",
                WriteExpression = "writer.WriteBase64StringValue({0})",
            };
        }

        return null;
    }

    private static WireType ClassifyArray(IArrayTypeSymbol array, HashSet<ITypeSymbol> stack, Compilation? compilation, bool unwrapValues)
    {
        if (array.Rank != 1)
        {
            return Unsupported(array, "only single-dimensional arrays have a JSON encoding — use a jagged array or a list of lists", compilation);
        }

        var element = Classify(array.ElementType, false, stack, compilation, unwrapValues);
        return element.Kind == WireKind.Unsupported
            ? element
            : new WireType
            {
                Kind = WireKind.Sequence,
                Sequence = SequenceShape.Array,
                Fqn = Fqn(array, compilation),
                Inner = element,
            };
    }

    private static WireType? TryClassifyDictionary(INamedTypeSymbol type, HashSet<ITypeSymbol> stack, Compilation? compilation, bool unwrapValues)
    {
        var definition = type.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (!DictionaryDefinitions.Contains(definition) || type.TypeArguments.Length != 2)
        {
            return null;
        }

        // A JSON object's keys are strings. Where both ends are generated (unwrapValues), a dictionary keyed by anything
        // else travels as an array of {"key":…,"value":…} pairs, the key as wire-capable as any value.
        if (type.TypeArguments[0].SpecialType != SpecialType.System_String && unwrapValues)
        {
            var key = Classify(type.TypeArguments[0], false, stack, compilation, unwrapValues);
            var held = Classify(type.TypeArguments[1], false, stack, compilation, unwrapValues);
            if (key.Kind == WireKind.Unsupported || held.Kind == WireKind.Unsupported)
            {
                var failed = key.Kind == WireKind.Unsupported ? key : held;
                return new WireType
                {
                    Kind = WireKind.Unsupported,
                    Fqn = failed.Fqn,
                    DiagnosticId = failed.DiagnosticId,
                    Reason = (key.Kind == WireKind.Unsupported ? "has a key that " : "has a value that ") + failed.Reason,
                };
            }

            return new WireType { Kind = WireKind.Dictionary, Fqn = Fqn(type, compilation), Key = key, Inner = held };
        }

        if (type.TypeArguments[0].SpecialType != SpecialType.System_String)
        {
            return Unsupported(
                type,
                "a dictionary travels as a JSON object, whose keys are strings — key type "
                + $"'{type.TypeArguments[0].ToDisplayString()}' has no key encoding — key it by string",
                compilation);
        }

        var value = Classify(type.TypeArguments[1], false, stack, compilation, unwrapValues);
        return value.Kind == WireKind.Unsupported
            ? value
            : new WireType
            {
                Kind = WireKind.Dictionary,
                Fqn = Fqn(type, compilation),
                Inner = value,
            };
    }

    private static WireType? TryClassifySequence(INamedTypeSymbol type, HashSet<ITypeSymbol> stack, Compilation? compilation, bool unwrapValues)
    {
        var definition = type.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (!SequenceDefinitions.TryGetValue(definition, out var shape) || type.TypeArguments.Length != 1)
        {
            return null;
        }

        var element = Classify(type.TypeArguments[0], false, stack, compilation, unwrapValues);
        return element.Kind == WireKind.Unsupported
            ? element
            : new WireType
            {
                Kind = WireKind.Sequence,
                Sequence = shape,
                Fqn = Fqn(type, compilation),
                Inner = element,
            };
    }

    // membersMayCarryFiles is true only for the message's own object. A file is addressed by its index
    // in the multipart body, and that index is written where the property sits in the JSON — so a file one
    // level down, inside a nested object or a list, has nowhere to be addressed from. Allowing it would
    // mean silently dropping the bytes.
    private static WireType ClassifyObject(
        INamedTypeSymbol type,
        HashSet<ITypeSymbol> stack,
        bool membersMayCarryFiles,
        Compilation? compilation,
        bool unwrapValues)
    {
        if (ObjectRejection(type) is { } reason)
        {
            return Unsupported(type, reason, compilation);
        }

        // A cycle would make the emitter recurse forever, and it has no JSON encoding anyway: the value
        // is infinite.
        if (!stack.Add(type))
        {
            return Unsupported(
                type,
                "it refers back to itself, and a value that contains itself has no finite encoding",
                compilation);
        }

        try
        {
            return DescribeObject(type, stack, membersMayCarryFiles, compilation, unwrapValues);
        }
        finally
        {
            stack.Remove(type);
        }
    }

    // Why an object of this type cannot travel at all, before any of its members is looked at.
    private static string? ObjectRejection(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Interface)
        {
            return "an interface names no single concrete type, so the receiver cannot know what to build — "
                   + "use the concrete type";
        }

        if (type.IsAbstract)
        {
            return "an abstract type cannot be constructed by the receiver — use a concrete type, or model the "
                   + "alternatives as separate messages";
        }

        if (type.SpecialType == SpecialType.System_Object)
        {
            return "'object' has no shape to encode — give the property its real type";
        }

        return type.IsGenericType
            ? "a generic type has no single wire shape — use a closed, concrete type"
            : null;
    }

    private static WireType DescribeObject(
        INamedTypeSymbol type,
        HashSet<ITypeSymbol> stack,
        bool membersMayCarryFiles,
        Compilation? compilation,
        bool unwrapValues)
    {
        var result = new WireType
        {
            Kind = WireKind.Object,
            Fqn = Fqn(type, compilation),
            IsReference = type.IsReferenceType,
            ValueObject = unwrapValues && AggregateShape.DeclaredValueBaseOf(type) is not null,
        };

        // A date range's ends are DateRange's From and To, and a derived range's constructor that takes them is written by
        // the value object generator, which this compilation's other generators cannot see: built through From and To.
        if (AggregateShape.IsDateRange(type))
        {
            return DescribeRange(type, result, stack, compilation, unwrapValues);
        }

        var properties = PublicProperties(type);

        var constructor = ChooseConstructor(type, properties);
        if (constructor is null)
        {
            return Unsupported(
                type,
                "the receiver has no way to build it: it needs either a public constructor whose "
                + "parameters all match properties, or a public parameterless constructor with settable "
                + "properties",
                compilation);
        }

        if (constructor.Parameters.Length > 0)
        {
            result.ConstructorParameters = constructor.Parameters.Select(p => p.Name).ToList();
        }

        foreach (var property in properties.Where(p => IsRestorable(p, constructor)))
        {
            if (IsCutNavigation(property.Type, type, stack))
            {
                continue;
            }

            // Only a directly file-typed property inherits the permission; anything else gets false,
            // which is what stops it flowing another level down.
            var memberAllowsFile = membersMayCarryFiles && IsRemoteFile(property.Type);
            var member = Classify(property.Type, memberAllowsFile, stack, compilation, unwrapValues);
            if (member.Kind == WireKind.Unsupported)
            {
                return MemberUnsupported(property, member, compilation);
            }

            result.Members.Add(new WireMember(
                property.Name,
                WireName(property),
                member,
                IsNullable(property.Type),
                IsRequired(property.Type)));
        }

        return result;
    }

    private static WireType DescribeRange(
        INamedTypeSymbol type, WireType result, HashSet<ITypeSymbol> stack, Compilation? compilation, bool unwrapValues)
    {
        result.ConstructorParameters = ["From", "To"];

        // Rask's own DateRange has no generated Create — only a range an app derives from it does — so it is made, and
        // asked, through its constructor.
        if (string.Equals(type.Name, "DateRange", StringComparison.Ordinal) &&
            string.Equals(type.ContainingNamespace?.ToDisplayString(), RaskValuesNamespace, StringComparison.Ordinal))
        {
            result.Maker = string.Empty;
        }

        foreach (var property in AggregateShape.StoredProperties(type))
        {
            var member = Classify(property.Type, false, stack, compilation, unwrapValues);
            if (member.Kind == WireKind.Unsupported)
            {
                return MemberUnsupported(property, member, compilation);
            }

            result.Members.Add(new WireMember(property.Name, WireName(property), member, IsNullable(property.Type), IsRequired(property.Type)));
        }

        return result;
    }

    // What a receiver could read off the type: its own public instance properties, not the record's EqualityContract.
    private static List<IPropertySymbol> PublicProperties(INamedTypeSymbol type) =>
        type.GetMembers()
            .OfType<IPropertySymbol>()
            .Where(p => p is
            {
                IsStatic: false,
                IsIndexer: false,
                DeclaredAccessibility: Accessibility.Public,
                GetMethod: not null,
            })
            .Where(p => !string.Equals(p.Name, "EqualityContract", StringComparison.Ordinal))
            .ToList();

    // A get-only property that no constructor parameter feeds cannot be restored, so sending it would be a
    // lie: the receiver would drop it. It is skipped rather than pretended.
    private static bool IsRestorable(IPropertySymbol property, IMethodSymbol constructor) =>
        constructor.Parameters.Length > 0
            ? constructor.Parameters.Any(p => string.Equals(p.Name, property.Name, StringComparison.OrdinalIgnoreCase))
            : property.SetMethod is { DeclaredAccessibility: Accessibility.Public };

    private static WireType MemberUnsupported(IPropertySymbol property, WireType member, Compilation? compilation) =>
        new()
        {
            Kind = WireKind.Unsupported,
            Fqn = Fqn(property.Type, compilation),
            DiagnosticId = member.DiagnosticId,
            Reason = $"'{property.Name}' has type '{property.Type.ToDisplayString()}', which {member.Reason}",
        };

    // Prefer the constructor that feeds the most properties — for a record that is the positional one,
    // which is the shape contracts almost always take. A public parameterless constructor is the
    // fallback, paired with settable properties.
    private static IMethodSymbol? ChooseConstructor(INamedTypeSymbol type, List<IPropertySymbol> properties)
    {
        var candidates = type.InstanceConstructors
            .Where(c => c.DeclaredAccessibility == Accessibility.Public)
            .ToList();

        var matching = candidates
            .Where(c => c.Parameters.Length > 0)
            .Where(c => c.Parameters.All(p => properties.Any(prop =>
                string.Equals(prop.Name, p.Name, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(c => c.Parameters.Length)
            .FirstOrDefault();

        return matching ?? candidates.FirstOrDefault(c => c.Parameters.Length == 0);
    }

    // [JsonPropertyName] wins where it is present, so a contract that already pinned its wire names keeps
    // them. Otherwise camelCase, matching what every other JSON producer in the ecosystem defaults to.
    //
    // Public so every generator names wire properties with it. A second implementation of "what is
    // this property called on the wire" would drift from this one, and the drift would land in the gap
    // between the C# that writes the JSON and the TypeScript that declares it — a runtime bug that
    // type-checks on both sides.
    public static string WireName(IPropertySymbol property)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (!string.Equals(
                    attribute.AttributeClass?.ToDisplayString(),
                    "System.Text.Json.Serialization.JsonPropertyNameAttribute",
                    StringComparison.Ordinal))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string pinned)
            {
                return pinned;
            }
        }

        return Identifiers.CamelCase(property.Name);
    }

    /// <summary>Whether a property of <paramref name="type" /> is declared nullable (<c>?</c>).</summary>
    /// <remarks>An implied id is a struct the error type cannot say it is: its `?` is Nullable&lt;T&gt;'s, a shape of its own.</remarks>
    public static bool IsNullable(ITypeSymbol type) =>
        type.NullableAnnotation == NullableAnnotation.Annotated && !TypedIdShape.IsImplied(type);

    /// <summary>
    ///     Whether a property of <paramref name="type" /> must be given: a reference declared without <c>?</c> in a
    ///     nullable context (<see cref="WireMember.Required" />).
    /// </summary>
    public static bool IsRequired(ITypeSymbol type) =>
        type.IsReferenceType && type.NullableAnnotation == NullableAnnotation.NotAnnotated && !TypedIdShape.IsImplied(type);

    // The file type a MESSAGE declares is Rask.Core's IRaskFile - the same one a file input hands a
    // component, on every host. Matched by name because a generator reads symbols: recognising it here
    // costs Rask.Cqrs no reference to Rask.Core, and keeps the mediator standalone.
    //
    // RemoteFile is not part of this. It is the wire-side carrier the transports pass around, and the
    // conversion between the two is emitted into the consumer's own compilation, which sees both.
    private static bool IsRemoteFile(ITypeSymbol type) =>
        string.Equals(type.Name, "IRaskFile", StringComparison.Ordinal) &&
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Core.Forms", StringComparison.Ordinal);

    private static WireType Scalar(ITypeSymbol type, string read, string write) => new()
    {
        Kind = WireKind.Scalar,
        Fqn = Fqn(type, null),
        ReadExpression = read,
        WriteExpression = write,
    };

    private static WireType Unsupported(ITypeSymbol type, string reason, Compilation? compilation) => new()
    {
        Kind = WireKind.Unsupported,
        Fqn = Fqn(type, compilation),
        Reason = reason,
    };

    // Through GeneratedModelShape so a generated read face inside the type — List<ProductRead> — is named in
    // full. Its bare name would not bind from the generated codec's namespace.
    private static string Fqn(ITypeSymbol type, Compilation? compilation) =>
        GeneratedModelShape.DisplayName(type, FqnFormat, compilation);

    private static readonly HashSet<string> DictionaryDefinitions = new(StringComparer.Ordinal)
    {
        "global::System.Collections.Generic.Dictionary<TKey, TValue>",
        "global::System.Collections.Generic.IDictionary<TKey, TValue>",
        "global::System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>",
        "global::System.Collections.Concurrent.ConcurrentDictionary<TKey, TValue>",
    };

    private static readonly Dictionary<string, SequenceShape> SequenceDefinitions = new(StringComparer.Ordinal)
    {
        ["global::System.Collections.Generic.List<T>"] = SequenceShape.List,
        ["global::System.Collections.Generic.IList<T>"] = SequenceShape.Interface,
        ["global::System.Collections.Generic.ICollection<T>"] = SequenceShape.Interface,
        ["global::System.Collections.Generic.IEnumerable<T>"] = SequenceShape.Interface,
        ["global::System.Collections.Generic.IReadOnlyList<T>"] = SequenceShape.Interface,
        ["global::System.Collections.Generic.IReadOnlyCollection<T>"] = SequenceShape.Interface,
    };
}
