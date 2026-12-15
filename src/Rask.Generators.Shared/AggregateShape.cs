using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     The one definition of what the <c>Rask.Data</c> generators and analyzers treat as an entity, an aggregate and a
///     value object — so the registry that maps them, the generator that writes them and the analyzers that check
///     them never disagree.
/// </summary>
/// <remarks>
///     Symbol-based and stateless: safe to call from any output callback over any compilation.
/// </remarks>
internal static partial class AggregateShape
{
    /// <summary>How deep value objects nest inside an entity before the walk stops.</summary>
    public const int MaxValueObjectDepth = 4;

    /// <summary>
    ///     The tenant column. The framework's on every entity, whether the entity declares the property or leaves
    ///     it a shadow one: never on a form model, so a post cannot set it, and never on a read face.
    /// </summary>
    public const string TenantColumn = "TenantId";

    private const string RaskDataNamespace = "Rask.Data";
    private const string RaskValuesNamespace = "Rask.Values";
    private const string EntityBase = "Entity";
    private const string AggregateBase = "Aggregate";

    // Rask.Values' Pricing: its currency and its five amounts. Read from Rask.Core's reference assembly, which keeps
    // neither their fields nor their private setters, so they are named rather than found.
    private static readonly string[] PricingMembers = ["Currency", "Gross", "Net", "Vat", "GrossUnit", "NetUnit"];

    /// <summary>
    ///     Walks the base chain to <c>Rask.Data.Entity&lt;TId&gt;</c>, handing back <c>TId</c>. Returns false for a type
    ///     that is not an entity at all.
    /// </summary>
    public static bool TryGetIdType(ITypeSymbol symbol, out ITypeSymbol? idType)
    {
        idType = null;

        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            // By name and namespace rather than by display string: the display string carries the type-parameter
            // name, which is not ours to depend on.
            if (current is { Name: EntityBase, TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                idType = current.TypeArguments[0];
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="symbol" /> derives from <c>Rask.Data.Entity&lt;TId&gt;</c> (an aggregate included).</summary>
    public static bool IsEntity(ITypeSymbol symbol) => TryGetIdType(symbol, out _);

    /// <summary>Whether <paramref name="symbol" /> derives from <c>Rask.Data.Aggregate&lt;TId&gt;</c>.</summary>
    public static bool IsAggregate(ITypeSymbol symbol)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: AggregateBase, TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A type that becomes a table: concrete, non-static, non-generic, and an entity.</summary>
    public static bool IsMappedEntity(INamedTypeSymbol symbol) =>
        symbol is { IsAbstract: false, IsStatic: false, IsGenericType: false } && IsEntity(symbol);

    /// <summary>A type the generated writes are emitted for: a mapped entity that is an aggregate root.</summary>
    public static bool IsWritableAggregate(INamedTypeSymbol symbol) =>
        IsMappedEntity(symbol) && IsAggregate(symbol) && IsNameableFromGeneratedCode(symbol);

    /// <summary>
    ///     Whether a property of <paramref name="type" /> is a value object: a composite that is not an entity, not a
    ///     collection, and not a value EF Core maps as a column on its own.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         No marker is needed. What an aggregate holds is part of it: a record, a struct or a plain class that is
    ///         not itself an entity is stored as columns on the owner's row.
    ///     </para>
    ///     <para>
    ///         Types from the framework and the providers (<c>System.*</c>, <c>Microsoft.*</c>, NetTopologySuite,
    ///         Npgsql) are never value objects: EF Core and its providers map those themselves.
    ///     </para>
    /// </remarks>
    public static bool IsValueObjectType(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named ||
            named.SpecialType != SpecialType.None ||
            named.TypeKind is not (TypeKind.Class or TypeKind.Struct) ||
            named.IsAbstract ||
            named.IsGenericType ||
            named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ||
            IsEntity(named) ||
            IsCollection(named) ||
            IsFrameworkType(named) ||
            IsCode(named))
        {
            return false;
        }

        return StoredProperties(named).Any();
    }

    /// <summary>
    ///     The value object a property of <paramref name="type" /> holds, or null when it holds none: the type
    ///     itself, or the one-value struct inside <c>T?</c> — optional, exactly as a nullable reference is.
    /// </summary>
    /// <remarks>
    ///     Only a struct that holds ONE value is unwrapped: it is a nullable column. A nullable struct of several
    ///     values is left as the plain value it has always been.
    /// </remarks>
    public static INamedTypeSymbol? ValueObjectTypeOf(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } optional)
        {
            return optional.TypeArguments[0] is INamedTypeSymbol held && IsValueObjectType(held) && HoldsOneValue(held) ? held : null;
        }

        // A secret or a password is one column through its own converter (its ciphertext, its hash), never a value object's.
        return type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol named && IsValueObjectType(named) &&
               !IsKeptUnread(named)
            ? named
            : null;
    }

    /// <summary>Whether a value object stores exactly one value that is not a value object itself.</summary>
    public static bool HoldsOneValue(INamedTypeSymbol valueObject)
    {
        var stored = StoredProperties(valueObject).Take(2).ToList();
        return stored.Count == 1 && ValueObjectTypeOf(stored[0].Type) is null;
    }

    /// <summary>
    ///     The properties of a value object that hold stored state: public getter, instance, and either a setter or a
    ///     backing field — a computed property (<c>Display =&gt; …</c>) is not one.
    /// </summary>
    /// <remarks>
    ///     A value object declared from a base that holds its value (<c>record DriverName(string Value) : Text(Value, MaxLength: 1000)</c>)
    ///     stores the base's <c>Value</c> and nothing else: the rules its base keeps are not state. One declared from
    ///     <c>Integer</c> (an <c>int</c> or a <c>long</c>) or <c>Value</c> stores its own positional members.
    /// </remarks>
    public static IEnumerable<IPropertySymbol> StoredProperties(INamedTypeSymbol type) =>
        DeclaredValueBaseOf(type) switch
        {
            "Text" or "Number" or "Day" or "Moment" => HeldValue(type),
            "DateRange" => DateRangeEnds(type),
            _ when IsRaskPricing(type) => PricingParts(type),
            _ => OwnStoredProperties(type),
        };

    private static bool IsRaskPricing(INamedTypeSymbol type) => string.Equals(type.Name, "Pricing", StringComparison.Ordinal) && IsRaskValuesType(type);

    private static IEnumerable<IPropertySymbol> PricingParts(INamedTypeSymbol type) =>
        PricingMembers.SelectMany(name => type.GetMembers(name).OfType<IPropertySymbol>());

    /// <summary>
    ///     Whether <paramref name="type" /> is Rask.Values' <c>DateRange</c> or a range an app derives from it
    ///     (<c>sealed partial record RefundPeriod : DateRange</c>): two days, <c>From</c> and <c>To</c>, stored as
    ///     <c>&lt;Property&gt;From</c> and <c>&lt;Property&gt;To</c>.
    /// </summary>
    public static bool IsDateRange(INamedTypeSymbol type) =>
        string.Equals(DeclaredValueBaseOf(type), "DateRange", StringComparison.Ordinal);

    private static readonly string[] DateRangeEndNames = ["From", "To"];

    // A date range's two ends, `From` then `To`, declared on Rask's DateRange.
    private static List<IPropertySymbol> DateRangeEnds(INamedTypeSymbol type)
    {
        var range = type;
        while (range.BaseType is { } next && !IsRaskDateRange(range))
        {
            range = next;
        }

        return [.. DateRangeEndNames.SelectMany(name => range.GetMembers(name).OfType<IPropertySymbol>())];
    }

    private static bool IsRaskDateRange(INamedTypeSymbol type) =>
        type is { Name: "DateRange", Arity: 0, ContainingType: null } && IsRaskValuesType(type);

    /// <summary>
    ///     Whether <paramref name="type" /> is Rask.Values' own <c>Moment</c> or <c>Day</c>: the one instant type and the
    ///     one calendar day, held as they are and derived from with rules of an app's own.
    /// </summary>
    public static bool IsRaskHeldBase(INamedTypeSymbol type) =>
        type is { Name: "Moment" or "Day", Arity: 0, ContainingType: null, IsAbstract: false } && IsRaskValuesType(type);

    // The base's `Value`: Text's for a kind of text (Email, Password, …), the base's own for the others — Moment's and
    // Day's own when the type is one of them.
    private static List<IPropertySymbol> HeldValue(INamedTypeSymbol type)
    {
        for (var current = IsRaskHeldBase(type) ? type : type.BaseType; current is not null; current = current.BaseType)
        {
            var held = current.GetMembers("Value").OfType<IPropertySymbol>().ToList();
            if (held.Count > 0)
            {
                return held;
            }
        }

        return [];
    }

    /// <summary>
    ///     The base record a one-value value object is declared from — <c>Text</c>, <c>Number</c>, <c>Integer</c>,
    ///     <c>Day</c> or <c>Moment</c> of Rask.Values, derived from directly, or <c>Value</c> for a record of ONE member
    ///     that is not a value object itself (<c>record Rank(int Value) : Value</c>) — or null for any other type.
    /// </summary>
    public static string? ValueBaseOf(INamedTypeSymbol type)
    {
        var valueBase = DeclaredValueBaseOf(type);
        return valueBase switch
        {
            "Text" or "Number" or "Integer" or "Day" or "Moment" => valueBase,
            "Value" when HoldsOneOwnValue(type) => valueBase,
            _ => null,
        };
    }

    // One positional member, and not a value object itself: `record Rank(int Value) : Value`.
    private static bool HoldsOneOwnValue(INamedTypeSymbol type)
    {
        var stored = OwnStoredProperties(type).Take(2).ToList();
        return stored.Count == 1 && ValueObjectTypeOf(stored[0].Type) is null;
    }

    private static IEnumerable<IPropertySymbol> OwnStoredProperties(INamedTypeSymbol type) =>
        type.GetMembers().OfType<IPropertySymbol>()
            .Where(p => !p.IsStatic && !p.IsIndexer && !HasOneShape.Is(p) &&
                        p.DeclaredAccessibility == Accessibility.Public &&
                        p.GetMethod is { DeclaredAccessibility: Accessibility.Public } &&
                        (p.SetMethod is not null || HasBackingField(p) || IsReferencedPositional(type, p)));

    // A type from a referenced assembly is read from its reference assembly, which holds no backing fields: there a
    // get-only property the public constructor takes (`record Money(decimal Amount, Currency Currency)`) is its state.
    private static bool IsReferencedPositional(INamedTypeSymbol type, IPropertySymbol property) =>
        type.DeclaringSyntaxReferences.IsEmpty &&
        type.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Any(a =>
            string.Equals(a.Name, property.Name, StringComparison.OrdinalIgnoreCase) &&
            SymbolEqualityComparer.Default.Equals(a.Type, property.Type)));

    /// <summary>
    ///     The Rask.Values base record a value object checked as it is made derives from directly — <c>Value</c>,
    ///     <c>Text</c>, <c>Number</c>, <c>Integer</c>, <c>Day</c>, <c>Moment</c>, <c>Range</c> or <c>FileValue</c> — or null
    ///     for any other type. A <c>FileValue</c> is a file on its way in, never a column: <see cref="ValueBaseOf" /> leaves it out.
    /// </summary>
    /// <remarks>
    ///     A record declared from one of the kinds of text — <c>Email</c>, <c>Phone</c>, <c>Url</c>, <c>Password</c>,
    ///     <c>Multiline</c> — is declared from <c>Text</c>: it holds a text, made and shaped as one (<see cref="TextKindOf" />
    ///     names the kind).
    /// </remarks>
    public static string? DeclaredValueBaseOf(INamedTypeSymbol type)
    {
        if (TextKindOf(type) is not null)
        {
            return "Text";
        }

        if (IsRaskDateRange(type) || (type.BaseType is { } range && IsRaskDateRange(range)))
        {
            return "DateRange";
        }

        // Moment and Day are held as they are too (`public Moment CreatedAt { get; }`): each is its own base.
        if (IsRaskHeldBase(type))
        {
            return type.Name;
        }

        return type.BaseType is { Name: "Value" or "Text" or "Number" or "Integer" or "Day" or "Moment" or "Range" or "FileValue", Arity: 0, ContainingType: null } valueBase &&
               IsRaskValuesType(valueBase)
            ? valueBase.Name
            : null;
    }

    /// <summary>
    ///     The kind of text a value object is declared from — <c>Email</c>, <c>Phone</c>, <c>Url</c>, <c>Password</c>,
    ///     <c>Multiline</c>, <c>TaxNumber</c> or <c>Iban</c> of Rask.Values, each a <c>Text</c> — or null for any other type, <c>Text</c> itself included.
    /// </summary>
    public static string? TextKindOf(INamedTypeSymbol type) =>
        type.BaseType is { Name: "Email" or "Phone" or "Url" or "Password" or "Multiline" or "TaxNumber" or "Iban", Arity: 0, ContainingType: null } kind &&
        IsRaskValuesType(kind) &&
        kind.BaseType is { Name: "Text" } text && IsRaskValuesType(text)
            ? kind.Name
            : null;

    /// <summary>
    ///     Whether <paramref name="type" /> is a value object declared from Rask.Values' <c>Password</c>: a column of its
    ///     hash when an aggregate holds it, never read back to a page.
    /// </summary>
    public static bool IsPassword(ITypeSymbol type) =>
        type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol named &&
        string.Equals(TextKindOf(named), "Password", StringComparison.Ordinal);

    /// <summary>
    ///     Whether <paramref name="type" /> is a value object declared from Rask.Values' <c>Secret</c>
    ///     (<c>record AmnisApiKey(string Value) : Secret</c>): a column of its ciphertext, never read back to a page.
    /// </summary>
    public static bool IsSecretKind(ITypeSymbol type)
    {
        if (type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is not INamedTypeSymbol { IsAbstract: false } named)
        {
            return false;
        }

        for (var current = named.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Secret", Arity: 0, ContainingType: null } && IsRaskValuesType(current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Whether <paramref name="type" /> is stored but never shown: a <c>Secret</c> or a <c>Password</c> value object, or
    ///     a <c>Rask.Auth.PasswordHash</c> — a hash of a password a person chose, which an offline guess could still open.
    /// </summary>
    public static bool IsSecret(ITypeSymbol type) => IsSecretKind(type) || IsPassword(type) || IsAuthValue(type, PasswordHashName);

    /// <summary>
    ///     Whether <paramref name="type" /> is a value an operation's form never reads back into its field — a
    ///     <c>Secret</c> or a <c>Password</c> — so an empty field keeps the stored one.
    /// </summary>
    public static bool IsKeptUnread(ITypeSymbol type) => IsSecretKind(type) || IsPassword(type);

    /// <summary>
    ///     Whether <paramref name="type" /> is one of Rask.Auth's hashed values — <c>PasswordHash</c> or
    ///     <c>SecretToken</c> — each a column of the hash text through its own converter (<c>{Type}Converter</c>), and never
    ///     a form's field: it is made from what a person typed or was handed, never edited.
    /// </summary>
    public static bool IsHashedValue(ITypeSymbol type) => IsAuthValue(type, PasswordHashName) || IsAuthValue(type, SecretTokenName);

    private const string PasswordHashName = "PasswordHash";
    private const string SecretTokenName = "SecretToken";

    private static bool IsAuthValue(ITypeSymbol type, string name) =>
        type is INamedTypeSymbol { Arity: 0, ContainingType: null } named &&
        string.Equals(named.Name, name, StringComparison.Ordinal) &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Auth", StringComparison.Ordinal);

    /// <summary>
    ///     Whether <paramref name="type" /> is a secret (<see cref="IsSecret" />) or holds one — a member of a value object, however
    ///     deep — so whatever is read for a page leaves it out.
    /// </summary>
    public static bool HoldsSecret(ITypeSymbol type) => HoldsSecret(type, 0);

    private static bool HoldsSecret(ITypeSymbol type, int depth)
    {
        if (IsSecret(type))
        {
            return true;
        }

        return depth < MaxValueObjectDepth &&
               type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol named &&
               IsValueObjectType(named) &&
               StoredProperties(named).Any(p => HoldsSecret(p.Type, depth + 1));
    }

    /// <summary>
    ///     Whether a value object declared from <c>Text</c> says an empty text is a value: <c>Text(Value, Required: false)</c>,
    ///     read from its base call as written (a constant <c>false</c>).
    /// </summary>
    public static bool AllowsEmptyText(INamedTypeSymbol type) =>
        DeclaredValueBaseOf(type) is "Text" &&
        type.DeclaringSyntaxReferences
            .Select(static r => r.GetSyntax())
            .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.RecordDeclarationSyntax>()
            .SelectMany(static d => d.BaseList?.Types.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.PrimaryConstructorBaseTypeSyntax>() ?? [])
            .SelectMany(static call => call.ArgumentList.Arguments)
            .Any(static a => string.Equals(a.NameColon?.Name.Identifier.ValueText, "Required", StringComparison.Ordinal) &&
                             a.Expression.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.FalseLiteralExpression));

    /// <summary>Whether <paramref name="type" /> derives, at any depth, from Rask.Values' <c>Value</c>.</summary>
    public static bool IsValueRecord(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Value", Arity: 0, ContainingType: null } && IsRaskValuesType(current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How generated code writes <paramref name="property" />, or null when it cannot.</summary>
    public static WriteKind? WriteKindOf(IPropertySymbol property)
    {
        if (!IsNameableFromGeneratedCode(property.ContainingType))
        {
            return null;
        }

        if (property.SetMethod is { IsInitOnly: false } setter)
        {
            return setter.DeclaredAccessibility == Accessibility.Public ? WriteKind.Public : WriteKind.Setter;
        }

        return HasBackingField(property) ? WriteKind.Field : null;
    }

    /// <summary><c>Entity&lt;TId&gt;.Id</c> as <paramref name="entity" /> inherits it, or null when it is not an entity.</summary>
    public static IPropertySymbol? KeyProperty(INamedTypeSymbol entity)
    {
        for (var current = entity.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: EntityBase, TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                return current.GetMembers("Id").OfType<IPropertySymbol>().FirstOrDefault();
            }
        }

        return null;
    }

    /// <summary>Whether every type from <paramref name="type" /> outwards can be named from generated code.</summary>
    public static bool IsNameableFromGeneratedCode(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsRaskDataType(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), RaskDataNamespace, StringComparison.Ordinal);

    private static bool IsRaskValuesType(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), RaskValuesNamespace, StringComparison.Ordinal);

    /// <summary>
    ///     Whether <paramref name="property" /> is computed: no setter and no field behind it, written in source
    ///     (<c>public Litres Total =&gt; new(…);</c>) — a query reads it as its body, and it is never a column.
    /// </summary>
    public static bool IsComputed(IPropertySymbol property) =>
        property.SetMethod is null && !property.DeclaringSyntaxReferences.IsEmpty && !HasBackingField(property);

    private static bool HasBackingField(IPropertySymbol property)
    {
        var definition = property.OriginalDefinition;
        return definition.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, definition));
    }

    private static bool IsCollection(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(static i => i.SpecialType == SpecialType.System_Collections_IEnumerable);

    private static bool IsFrameworkType(INamedTypeSymbol type)
    {
        var ns = type.ContainingNamespace?.ToDisplayString() ?? "";
        return string.Equals(ns, "System", StringComparison.Ordinal) || ns.StartsWith("System.", StringComparison.Ordinal) ||
               string.Equals(ns, "Microsoft", StringComparison.Ordinal) || ns.StartsWith("Microsoft.", StringComparison.Ordinal) ||
               ns.StartsWith("NetTopologySuite", StringComparison.Ordinal) ||
               ns.StartsWith("Npgsql", StringComparison.Ordinal);
    }
}
