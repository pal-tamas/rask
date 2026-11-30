using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     The one definition of what <c>ModelInputGenerator</c> generates for a <c>Rask.Data.Aggregate&lt;TId&gt;</c>:
///     which classes get a model, what the model is called, and which properties — and value-object
///     models — it carries.
/// </summary>
/// <remarks>
///     <para>
///         Shared as source because source generators cannot see each other's output. In the compilation
///         that declares <c>Product</c>, every OTHER generator sees <c>ProductModel</c> as an unresolved
///         error type with no members. A validator registry, a wire codec or an API client that has to
///         name or encode the model reconstructs it from here instead — and a second copy of these rules
///         would drift from the generator, with the drift landing as a codec that silently drops a field.
///     </para>
///     <para>
///         Symbol-based and stateless: nothing here is cached across calls, so it is safe to call from an
///         output callback over any compilation.
///     </para>
/// </remarks>
internal static class GeneratedModelShape
{
    /// <summary>The suffix the generated model takes after the entity's name.</summary>
    public const string ModelSuffix = "Model";

    /// <summary>How deep value objects nest inside a model before the rest is copied as plain values.</summary>
    public const int MaxValueObjectDepth = 4;

    private const string RaskDataNamespace = "Rask.Data";
    private const string NotMappedAttribute = "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute";

    /// <summary>The display format generated code names types in: fully qualified, keeping <c>?</c>.</summary>
    public static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // ---- entities -------------------------------------------------------------------------------

    /// <summary>
    ///     Walks the base chain to <c>Rask.Data.Entity&lt;TId&gt;</c>, handing back <c>TId</c>. Returns false for a
    ///     class that is not an entity at all.
    /// </summary>
    public static bool TryGetIdType(INamedTypeSymbol symbol, out ITypeSymbol? idType) =>
        AggregateShape.TryGetIdType(symbol, out idType);

    /// <summary>
    ///     Whether <paramref name="symbol" /> is a type the model generator considers at all: a concrete, non-static,
    ///     non-generic AGGREGATE. Only an aggregate is edited through a form. A candidate may still be refused a
    ///     model: a nested type, a name <see cref="ClashingType" /> finds taken, or a composite key its holder's
    ///     form cannot carry as rows (<c>ModelInputGenerator</c> names each refusal).
    /// </summary>
    public static bool IsCandidate(INamedTypeSymbol symbol) => AggregateShape.IsMappedEntity(symbol);

    /// <summary>Whether <paramref name="symbol" /> is a child: an entity that is not a root of its own.</summary>
    /// <remarks>
    /// A child gets a model so its parent's form can carry it, but no write surface of its own: it is created,
    /// changed and removed as part of the aggregate that holds it, never off its own type.
    /// </remarks>
    public static bool IsChildEntity(INamedTypeSymbol symbol) =>
        AggregateShape.IsMappedEntity(symbol) && !AggregateShape.IsAggregate(symbol);

    /// <summary>
    ///     A hand-written type already occupying the model's name beside <paramref name="entity" /> that the
    ///     generator cannot extend (it is not a <c>partial</c> class), or null when the name is free.
    /// </summary>
    public static INamedTypeSymbol? ClashingType(INamedTypeSymbol entity) =>
        entity.ContainingNamespace.GetTypeMembers(ModelName(entity)) is { Length: > 0 } existing &&
        !existing.All(IsPartialSourceClass)
            ? existing[0]
            : null;

    /// <summary>The model's simple name: <c>ProductModel</c>.</summary>
    public static string ModelName(INamedTypeSymbol entity) => entity.Name + ModelSuffix;

    /// <summary>The model's fully qualified name, ready to emit: <c>global::Shop.ProductModel</c>.</summary>
    public static string ModelFqn(INamedTypeSymbol entity) =>
        (entity.ContainingNamespace is null || entity.ContainingNamespace.IsGlobalNamespace
            ? "global::"
            : "global::" + entity.ContainingNamespace.ToDisplayString() + ".") + ModelName(entity);

    /// <summary>
    ///     The entity whose generated model <paramref name="type" /> is, as another generator sees it — or
    ///     null when it is not one.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Two shapes answer. An <b>error type</b> named <c>XModel</c> is the usual one: the model is
    ///         generated beside the entity, so in that same compilation no other generator can resolve it.
    ///         The entity must then be the ONLY model-bearing entity named <c>X</c> declared in the
    ///         compilation — within the error type's namespace when it was written qualified — because an
    ///         unresolved simple name carries nothing else to choose by.
    ///     </para>
    ///     <para>
    ///         A <b>hand-written <c>partial</c> class</b> named <c>XModel</c> in the entity's own namespace
    ///         is the other. It resolves, but only to the author's half: every generated property is
    ///         missing from it, and encoding what is visible would send a model with none of its values.
    ///     </para>
    /// </remarks>
    public static INamedTypeSymbol? EntityFor(ITypeSymbol type, Compilation compilation) =>
        EntitiesFor(type, compilation) is { Count: 1 } one ? one[0] : null;

    /// <summary>
    ///     Every entity whose generated model <paramref name="type" /> could be, by the rules of
    ///     <see cref="EntityFor" />. More than one means an unqualified name that nothing a generator can see
    ///     chooses between — the using directives that settle it for the compiler are not on the symbol.
    /// </summary>
    public static IReadOnlyList<INamedTypeSymbol> EntitiesFor(ITypeSymbol type, Compilation compilation)
    {
        if (type is not INamedTypeSymbol { Arity: 0, ContainingType: null } named ||
            named.Name.Length <= ModelSuffix.Length ||
            !named.Name.EndsWith(ModelSuffix, StringComparison.Ordinal))
        {
            return [];
        }

        var unresolved = named.TypeKind == TypeKind.Error;
        if (!unresolved && !(named.TypeKind == TypeKind.Class && IsPartialSourceClass(named)))
        {
            return [];
        }

        var qualifier = named.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : null;
        var entityName = named.Name.Substring(0, named.Name.Length - ModelSuffix.Length);

        var found = new List<INamedTypeSymbol>();
        foreach (var symbol in compilation.GetSymbolsWithName(entityName, SymbolFilter.Type))
        {
            if (symbol is not INamedTypeSymbol candidate || candidate.ContainingType is not null ||
                !IsCandidate(candidate))
            {
                continue;
            }

            var candidateNamespace = candidate.ContainingNamespace is { IsGlobalNamespace: false } cns
                ? cns.ToDisplayString()
                : null;

            // A resolved partial is in a real namespace, so the entity must share it exactly; an unresolved
            // name only constrains the namespace when the author qualified it.
            if ((!unresolved || qualifier is not null) && !string.Equals(candidateNamespace, qualifier, StringComparison.Ordinal))
            {
                continue;
            }

            if (!found.Contains(candidate, SymbolEqualityComparer.Default))
            {
                found.Add(candidate);
            }
        }

        return found;
    }

    /// <summary>
    ///     The entity whose generated read face <paramref name="type" /> is — an unresolved <c>ProductRead</c> —
    ///     by the rules <see cref="EntityFor" /> holds a model to; null when it is not one.
    /// </summary>
    public static INamedTypeSymbol? ReadEntityFor(ITypeSymbol type, Compilation compilation)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Error, Arity: 0, ContainingType: null } named ||
            named.Name.Length <= ReadFaceName.Suffix.Length ||
            !named.Name.EndsWith(ReadFaceName.Suffix, StringComparison.Ordinal))
        {
            return null;
        }

        var qualifier = named.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : null;
        var stem = named.Name.Substring(0, named.Name.Length - ReadFaceName.Suffix.Length);

        // A nested entity's face carries its parents' names in front, so the entity's own name ends the stem.
        var found = compilation
            .GetSymbolsWithName(name => stem.EndsWith(name, StringComparison.Ordinal), SymbolFilter.Type)
            .OfType<INamedTypeSymbol>()
            .Where(candidate => AggregateShape.IsMappedEntity(candidate)
                                && string.Equals(ReadFaceName.Of(candidate), named.Name, StringComparison.Ordinal)
                                && (qualifier is null || string.Equals(
                                    candidate.ContainingNamespace is { IsGlobalNamespace: false } cns ? cns.ToDisplayString() : null,
                                    qualifier,
                                    StringComparison.Ordinal)))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .Take(2)
            .ToList();
        return found.Count == 1 ? found[0] : null;
    }

    /// <summary>
    ///     The full name of the type another Rask generator makes that the unresolved <paramref name="type" /> names —
    ///     a model or a read face — or null when it names neither.
    /// </summary>
    public static string? GeneratedFqn(ITypeSymbol type, Compilation compilation)
    {
        if (type.TypeKind != TypeKind.Error)
        {
            return null;
        }

        if (EntityFor(type, compilation) is { } entity)
        {
            return ModelFqn(entity);
        }

        return ReadEntityFor(type, compilation) is { } read ? ReadFaceName.Fqn(read) : null;
    }

    /// <summary>
    ///     <paramref name="type" /> displayed in <paramref name="format" />, with every unresolved type another Rask
    ///     generator makes inside it — <c>ProductModel</c>, <c>List&lt;ProductRead&gt;</c> — written as its fully
    ///     qualified name.
    /// </summary>
    /// <remarks>
    ///     An error type displays as the bare name its author wrote, and a bare name emitted into generated
    ///     code in another namespace does not bind. A type that mentions no generated model is displayed
    ///     exactly as before, so no existing generated output changes.
    /// </remarks>
    public static string DisplayName(ITypeSymbol type, SymbolDisplayFormat format, Compilation? compilation) =>
        compilation is null || !MentionsUnresolvedModel(type, compilation)
            ? type.ToDisplayString(format)
            : Rebuild(type, format, compilation);

    /// <summary>
    ///     The unresolved generated model inside <paramref name="type" /> when it is <c>ProductModel?</c> — or
    ///     null when it is anything else.
    /// </summary>
    /// <remarks>
    ///     The compiler cannot tell that a type it cannot find is a class, so an unresolved <c>ProductModel?</c>
    ///     binds as <c>Nullable&lt;ProductModel&gt;</c>, a nullable VALUE type. A generated model is a class, so
    ///     what the author wrote is a nullable reference: the model itself, which may be null.
    /// </remarks>
    public static ITypeSymbol? NullableUnresolvedModel(ITypeSymbol type, Compilation compilation) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } nullable &&
        nullable.TypeArguments[0].TypeKind == TypeKind.Error &&
        EntitiesFor(nullable.TypeArguments[0], compilation).Count > 0
            ? nullable.TypeArguments[0]
            : null;

    // A read face is a class too, so an unresolved `ProductRead?` is displayed as the nullable reference it is.
    private static ITypeSymbol? NullableUnresolvedGenerated(ITypeSymbol type, Compilation compilation) =>
        NullableUnresolvedModel(type, compilation) ??
        (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } nullable &&
         ReadEntityFor(nullable.TypeArguments[0], compilation) is not null
            ? nullable.TypeArguments[0]
            : null);

    private static bool MentionsUnresolvedModel(ITypeSymbol type, Compilation compilation) =>
        type switch
        {
            IArrayTypeSymbol array => MentionsUnresolvedModel(array.ElementType, compilation),
            INamedTypeSymbol { TypeKind: TypeKind.Error } error when GeneratedFqn(error, compilation) is not null => true,
            INamedTypeSymbol named => named.TypeArguments.Any(t => MentionsUnresolvedModel(t, compilation)),
            _ => false,
        };

    private static string Rebuild(ITypeSymbol type, SymbolDisplayFormat format, Compilation compilation)
    {
        var annotated = (format.MiscellaneousOptions & SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier) != SymbolDisplayMiscellaneousOptions.None
                        && type.NullableAnnotation == NullableAnnotation.Annotated
                        && !type.IsValueType
                ? "?"
                : "";

        switch (type)
        {
            case IArrayTypeSymbol array:
                return Rebuild(array.ElementType, format, compilation) + "[" + new string(',', array.Rank - 1) + "]" + annotated;

            case INamedTypeSymbol { TypeKind: TypeKind.Error } error when GeneratedFqn(error, compilation) is { } generated:
                return generated + annotated;

            // Displayed as the nullable reference it is, not as Nullable<T> around a class.
            case INamedTypeSymbol nullable when NullableUnresolvedGenerated(nullable, compilation) is { } inner:
                return Rebuild(inner, format, compilation) +
                       ((format.MiscellaneousOptions & SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier) != SymbolDisplayMiscellaneousOptions.None ? "?" : "");

            case INamedTypeSymbol { TypeArguments.Length: > 0 } generic when MentionsUnresolvedModel(generic, compilation):
                var definition = generic.ToDisplayString(format
                    .WithGenericsOptions(SymbolDisplayGenericsOptions.None)
                    .RemoveMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
                return definition + "<" +
                       string.Join(", ", generic.TypeArguments.Select(t => Rebuild(t, format, compilation))) +
                       ">" + annotated;

            default:
                return type.ToDisplayString(format);
        }
    }

    // ---- the model ------------------------------------------------------------------------------

    /// <summary>The properties and value-object models the generated model of <paramref name="entity" /> carries.</summary>
    public static ModelShape Describe(INamedTypeSymbol entity, CancellationToken cancellationToken = default)
    {
        TryGetIdType(entity, out var idType);

        var valueObjects = new ValueObjectCollector(ModelName(entity));
        var members = MembersOf(entity, valueObjects, cancellationToken);
        var key = AggregateShape.KeyProperty(entity);

        // The one framework column a form carries: the aggregate's Version, read into the model and sent back so a
        // stale save is refused. CreatedAt, UpdatedAt and DeletedAt are the framework's and never on the model.
        // An aggregate that does not say IVersioned has no Version column, so its model
        // carries none and a save compares none.
        if (AggregateShape.HasVersion(entity) && VersionProperty(entity) is { } version)
        {
            members.Add(new ModelMember(version, ModelMemberRole.Version, null, null));
        }

        var children = new List<ModelChild>();
        var collections = new List<ModelValueCollection>();
        var composite = new List<ModelCompositeChild>();

        foreach (var property in Properties(entity))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (DescribeChild(entity, property) is { } child)
            {
                AddChild(entity, child, children, composite);
                continue;
            }

            // The element's nested model is registered through the SAME collector as every other value
            // object, so `Money` reached through a collection and `Money` reached directly are one class.
            if (DescribeValueCollection(entity, property) is { } collection)
            {
                collections.Add(new ModelValueCollection(
                    collection.Property,
                    collection.Element,
                    collection.ValueObject,
                    collection.Field,
                    collection.ValueObject is null
                        ? null
                        : valueObjects.Of(collection.ValueObject, 0, ImmutableHashSet<string>.Empty)));
            }
        }

        return new ModelShape(entity, idType, key, members, valueObjects.Shapes, children, collections, composite);
    }

    // A row keyed by several columns is carried as a list of ids or of rows, matched by its key — or, when it cannot be,
    // kept with the reason, which RASK106 reports on a holder that has a form.
    private static void AddChild(
        INamedTypeSymbol entity, ModelChild child, List<ModelChild> children, List<ModelCompositeChild> composite)
    {
        if (!CompositeKeyShape.HasCompositeKey(child.ChildType))
        {
            children.Add(child);
        }
        else if (CompositeChildForm.For(entity, child) is { } form)
        {
            composite.Add(new ModelCompositeChild(child, form));
        }
    }

    /// <summary>
    ///     The child collection <paramref name="property" /> is, or null when it is not one.
    /// </summary>
    /// <remarks>
    ///     A collection of <c>Entity&lt;TId&gt;</c> that is not an <c>Aggregate&lt;TId&gt;</c>. Everything else —
    ///     a collection of values, of value objects, or of other aggregate roots — is not a child, and the last of
    ///     those is what RASK087 warns about.
    /// </remarks>
    public static ModelChild? DescribeChild(INamedTypeSymbol entity, IPropertySymbol property)
    {
        if (property.IsStatic || property.IsIndexer ||
            property.DeclaredAccessibility != Accessibility.Public ||
            property.GetMethod is not { DeclaredAccessibility: Accessibility.Public } ||
            HasAttribute(property, NotMappedAttribute) ||
            CollectionElement(property.Type) is not { } element ||
            !AggregateShape.IsEntity(element) ||
            AggregateShape.IsAggregate(element) ||
            element is not INamedTypeSymbol childType ||
            IsComputed(entity, property, element))
        {
            return null;
        }

        // Written through the property when its own type can be added to — `List<Line> Lines { get; }` — and
        // through the backing field when it hands out a read-only view, which is the shape Rask recommends.
        if (ImplementsCollectionOf(property.Type, element))
        {
            return new ModelChild(property, childType, ModelChildAccess.Property, null);
        }

        var fields = FieldsHolding(property, element);

        // Exactly one, or Rask would be guessing which field the property hands out.
        if (fields.Count == 1)
        {
            return new ModelChild(property, childType, ModelChildAccess.Field, fields[0]);
        }

        // No field, but a property a list can be written back to: `Lines { get; private set; } = []`.
        return WriteKindOf(property) is not null && TakesAList(property.Type)
            ? new ModelChild(property, childType, ModelChildAccess.Replace, null)
            : new ModelChild(property, childType, ModelChildAccess.None, null);
    }

    // A view computed from a collection the aggregate already stores — `OpenLines => _lines.Where(…)` beside `Lines =>
    // _lines`, `SortedTags => _tags.Order().ToList()` beside `Tags => _tags` — is not a collection of its own: no
    // setter, no backing field, a getter that makes something of a field rather than handing it out, and a sibling
    // of the same element that IS stored. Without that sibling the property is the only way the children are reached,
    // and keeps the older answer (the one field behind it, or RASK088), so no column of an existing app moves.
    private static bool IsComputed(INamedTypeSymbol entity, IPropertySymbol property, ITypeSymbol element) =>
        property.SetMethod is null &&
        !HasBackingField(property) &&
        Getter(property) is { } getter && !HandsOutAField(property.ContainingType, getter) &&
        Properties(entity).Any(sibling =>
            !SymbolEqualityComparer.Default.Equals(sibling, property) && !sibling.IsStatic &&
            CollectionElement(sibling.Type) is { } held && SymbolEqualityComparer.Default.Equals(held, element) &&
            IsStored(sibling));

    // Stored state: a setter, the compiler's backing field, or a getter that hands out a field.
    private static bool IsStored(IPropertySymbol property) =>
        property.SetMethod is not null ||
        HasBackingField(property) ||
        (Getter(property) is { } getter && HandsOutAField(property.ContainingType, getter));

    // What the getter returns, when its source is in this compilation and is one expression; null otherwise.
    private static ExpressionSyntax? Getter(IPropertySymbol property) =>
        property.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()).OfType<PropertyDeclarationSyntax>().FirstOrDefault()
            is { } declaration
            ? Returned(declaration)
            : null;

    // The expression a getter returns: `=> x`, `get => x` or `get { return x; }`. Null for any other body.
    private static ExpressionSyntax? Returned(PropertyDeclarationSyntax declaration)
    {
        if (declaration.ExpressionBody is { } arrow)
        {
            return arrow.Expression;
        }

        var getter = declaration.AccessorList?.Accessors.FirstOrDefault(static a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
        return getter?.ExpressionBody?.Expression ??
               (getter?.Body?.Statements is { Count: 1 } statements && statements[0] is ReturnStatementSyntax { Expression: { } returned }
                   ? returned
                   : null);
    }

    // `_lines`, `this._lines`, `(IReadOnlyList<Line>)_lines`, `_lines!` or `_lines.AsReadOnly()`, naming an instance field.
    private static bool HandsOutAField(INamedTypeSymbol owner, ExpressionSyntax expression)
    {
        while (true)
        {
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    expression = parenthesized.Expression;
                    continue;
                case CastExpressionSyntax cast:
                    expression = cast.Expression;
                    continue;
                case PostfixUnaryExpressionSyntax suppressed when suppressed.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                    expression = suppressed.Operand;
                    continue;
                case InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0, Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AsReadOnly" } readOnly }:
                    expression = readOnly.Expression;
                    continue;
                case MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } member:
                    expression = member.Name;
                    continue;
                case IdentifierNameSyntax name:
                    return owner.GetMembers(name.Identifier.ValueText).OfType<IFieldSymbol>().Any(static f => !f.IsStatic);
                default:
                    return false;
            }
        }
    }

    // The fields beside the property that could be what it hands out — on the type that declares it, which for a
    // property an abstract base declares is the base and not the entity.
    private static List<IFieldSymbol> FieldsHolding(IPropertySymbol property, ITypeSymbol element) =>
        property.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .Where(f => !f.IsStatic && !f.IsConst && ImplementsCollectionOf(f.Type, element))
            .ToList();

    // IEnumerable<T>, IReadOnlyCollection<T> or IReadOnlyList<T>: a List<T> of the same element can be assigned.
    private static bool TakesAList(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsGenericType: true } named &&
        named.ConstructedFrom.SpecialType is SpecialType.System_Collections_Generic_IEnumerable_T
            or SpecialType.System_Collections_Generic_IReadOnlyCollection_T
            or SpecialType.System_Collections_Generic_IReadOnlyList_T;

    /// <summary>
    ///     The collection of values <paramref name="property" /> is, or null when it is not one.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A collection whose element is neither an entity nor an aggregate: <c>IReadOnlyList&lt;string&gt;
    ///         Tags</c>, <c>IReadOnlyList&lt;Stop&gt; Stops</c>. Both are one column — a primitive collection for
    ///         plain values, a JSON column for value objects — and both are replaced wholesale, which is what a
    ///         value is. A collection that wants its own identity is a collection of <c>Entity&lt;TId&gt;</c>
    ///         instead, and <see cref="DescribeChild" /> answers for that one.
    ///     </para>
    ///     <para>
    ///         Null for anything Rask has no column for — a <c>Dictionary</c>, a collection of some framework
    ///         type — which is left to the entity's own <c>Configure</c> rather than guessed at.
    ///     </para>
    /// </remarks>
    public static ModelValueCollection? DescribeValueCollection(INamedTypeSymbol entity, IPropertySymbol property)
    {
        if (property.IsStatic || property.IsIndexer ||
            property.DeclaredAccessibility != Accessibility.Public ||
            property.GetMethod is not { DeclaredAccessibility: Accessibility.Public } ||
            HasAttribute(property, NotMappedAttribute) ||
            // A byte[] is a BLOB, not a collection of bytes — and it implements IEnumerable<byte>, so
            // without this it would be mapped as one and every file column would change shape.
            property.Type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte } ||
            CollectionElement(property.Type) is not { } element ||
            AggregateShape.IsEntity(element) ||
            IsComputed(entity, property, element))
        {
            return null;
        }

        var valueObject = AggregateShape.IsValueObjectType(element) ? element as INamedTypeSymbol : null;

        if (valueObject is null && !IsStorableValue(element))
        {
            return null;
        }

        // Written through the property when it has a setter, and through the one backing field when it hands
        // out a read-only view — the shape Rask recommends, and the shape that is silently unmapped today.
        if (property.SetMethod is { IsInitOnly: false })
        {
            return new ModelValueCollection(property, element, valueObject, null);
        }

        var fields = FieldsHolding(property, element);

        // Exactly one, or Rask would be guessing which field the property hands out. None means the property
        // is computed, which is not stored state at all.
        return fields.Count == 1 ? new ModelValueCollection(property, element, valueObject, fields[0]) : null;
    }

    /// <summary>Every collection of values <paramref name="entity" /> holds, its bases included.</summary>
    /// <param name="entity">The entity to walk.</param>
    public static IEnumerable<ModelValueCollection> ValueCollectionsOf(INamedTypeSymbol entity)
    {
        foreach (var property in Properties(entity))
        {
            if (DescribeValueCollection(entity, property) is { } collection)
            {
                yield return collection;
            }
        }
    }

    /// <summary>Whether <paramref name="type" /> is a value a column can hold on its own.</summary>
    private static bool IsStorableValue(ITypeSymbol type)
    {
        var bare = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

        return bare.TypeKind == TypeKind.Enum ||
               bare.SpecialType is >= SpecialType.System_Boolean and <= SpecialType.System_String ||
               bare.ToDisplayString() is "System.Guid" or "System.DateTime" or "System.DateTimeOffset"
                   or "System.TimeSpan" or "System.DateOnly" or "System.TimeOnly" or "System.Uri";
    }

    /// <summary>The <c>T</c> of the <c>IEnumerable&lt;T&gt;</c> <paramref name="type" /> is, or null.</summary>
    private static ITypeSymbol? CollectionElement(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String)
        {
            return null;
        }

        if (type is INamedTypeSymbol { IsGenericType: true } named &&
            named.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
        {
            return named.TypeArguments[0];
        }

        foreach (var contract in type.AllInterfaces)
        {
            if (contract.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            {
                return contract.TypeArguments[0];
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="type" /> is an <c>ICollection&lt;TElement&gt;</c> generated code can add to.</summary>
    private static bool ImplementsCollectionOf(ITypeSymbol type, ITypeSymbol element)
    {
        if (type is INamedTypeSymbol { IsGenericType: true } named &&
            named.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_ICollection_T &&
            SymbolEqualityComparer.Default.Equals(named.TypeArguments[0], element))
        {
            return true;
        }

        return type.AllInterfaces.Any(i =>
            i.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_ICollection_T &&
            SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], element));
    }

    /// <summary>
    ///     The properties <paramref name="entity" /> holds — its own and every base's up to Rask's, so what an
    ///     abstract base declares is the entity's exactly as what it declares itself.
    /// </summary>
    /// <remarks>
    ///     Derived members first, so a property re-declared lower down hides the base one by name. The walk stops at
    ///     Rask's own bases, whose members (Id, the timestamps, Version, DeletedAt, the events) are the framework's —
    ///     and so is a TenantId the entity declares, which a form must never carry.
    /// </remarks>
    /// <param name="entity">The entity to walk.</param>
    public static IEnumerable<IPropertySymbol> Properties(INamedTypeSymbol entity)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Stops at the framework's bases: Rask.Data's (Id, the timestamps, Version) and Rask.Auth's Authenticatable, whose
        // credentials a form must never write.
        for (var type = entity; type is not null && !IsRaskDataType(type) && !IsRaskAuthBase(type); type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>().Where(p =>
                         seen.Add(p.Name) && !string.Equals(p.Name, AggregateShape.TenantColumn, StringComparison.Ordinal)))
            {
                yield return property;
            }
        }
    }

    private static ModelMember? DescribeMember(IPropertySymbol property, ValueObjectCollector valueObjects)
    {
        if (property.IsStatic || property.IsIndexer ||
            property.DeclaredAccessibility != Accessibility.Public ||
            property.GetMethod is not { DeclaredAccessibility: Accessibility.Public })
        {
            return null;
        }

        // A secret is set by an operation that takes the plain value (Secret.Applied) and is never a form's: a model that
        // carried it would be filled with it, and a save from the model would write it back. A hashed value (PasswordHash,
        // SecretToken) is made from what was typed or handed out, so it is never a form's either.
        if (HasAttribute(property, NotMappedAttribute) || IsNavigationOrCollection(property.Type) || AggregateShape.IsSecret(property.Type) ||
            AggregateShape.IsHashedValue(property.Type))
        {
            return null;
        }

        if (WriteKindOf(property) is not { } write)
        {
            // Computed — no setter and no backing field — so EF Core does not map it either.
            return null;
        }

        return new ModelMember(
            property, ModelMemberRole.Value, write, valueObjects.Of(property.Type, 0, ImmutableHashSet<string>.Empty));
    }

    // The plain members, in declaration order. A BelongsTo is carried as the id it holds, under its own name; the key
    // generated beside it, where a compilation can see it (an aggregate compiled into a referenced assembly), is that
    // same member and is not carried twice.
    private static List<ModelMember> MembersOf(
        INamedTypeSymbol entity, ValueObjectCollector valueObjects, CancellationToken cancellationToken)
    {
        var members = new List<ModelMember>();
        var references = ReferencesOf(entity);
        var keys = new HashSet<string>(references.Values.Select(static r => r.Stored), StringComparer.Ordinal);

        foreach (var property in Properties(entity))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (references.TryGetValue(property.Name, out var reference))
            {
                members.Add(reference);
            }
            else if (!BelongsToShape.Is(property) && !keys.Contains(property.Name) &&
                     DescribeMember(property, valueObjects) is { } member)
            {
                members.Add(member);
            }
        }

        return members;
    }

    // Every BelongsTo the model carries, by the reference's name: one Rask completes, so its key exists to be read and
    // written. One RASK194 refuses has no key, and the model leaves it out rather than add errors to that one.
    private static Dictionary<string, ModelMember> ReferencesOf(INamedTypeSymbol entity)
    {
        var references = new Dictionary<string, ModelMember>(StringComparer.Ordinal);
        foreach (var property in BelongsToShape.Of(entity))
        {
            if (ReferenceOf(entity, property) is { } reference)
            {
                references[property.Name] = reference;
            }
        }

        return references;
    }

    private static ModelMember? ReferenceOf(INamedTypeSymbol entity, IPropertySymbol property)
    {
        if (property.DeclaredAccessibility != Accessibility.Public ||
            !IsNameableFromGeneratedCode(property.ContainingType) ||
            BelongsToShape.KeyTypeOf(property) is not { } key ||
            Refused(property))
        {
            return null;
        }

        // The key is generated with a private setter. Invisible to a generator beside it, it is written by that setter —
        // compiled into a referenced assembly, it is a symbol and says so itself.
        var stored = Properties(entity).FirstOrDefault(p => string.Equals(p.Name, BelongsToShape.KeyName(property), StringComparison.Ordinal));
        var write = stored is null ? ModelWriteKind.Setter : WriteKindOf(stored);
        return write is { } kind ? ModelMember.Reference(property, key, kind) : null;
    }

    // What RASK194 refuses, asked of the declaration where there is one: a reference compiled elsewhere was completed there.
    private static bool Refused(IPropertySymbol property) =>
        property.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()).OfType<PropertyDeclarationSyntax>().FirstOrDefault()
            is { } declaration &&
        BelongsToShape.ProblemsOf(property, declaration).Count > 0;

    // Aggregate<TId>.Version as the aggregate inherits it.
    private static IPropertySymbol? VersionProperty(INamedTypeSymbol entity)
    {
        for (var current = entity.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Aggregate", TypeArguments.Length: 1 } && IsRaskDataType(current))
            {
                return current.GetMembers("Version").OfType<IPropertySymbol>().FirstOrDefault();
            }
        }

        return null;
    }

    /// <summary>How generated code writes <paramref name="property" />, or null when it cannot.</summary>
    public static ModelWriteKind? WriteKindOf(IPropertySymbol property)
    {
        if (!IsNameableFromGeneratedCode(property.ContainingType))
        {
            return null;
        }

        if (property.SetMethod is { IsInitOnly: false } setter)
        {
            return setter.DeclaredAccessibility == Accessibility.Public ? ModelWriteKind.Public : ModelWriteKind.Setter;
        }

        return HasBackingField(property) ? ModelWriteKind.Field : null;
    }

    /// <summary>
    ///     Builds each value object's nested model once per entity, however many places it appears.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Only one nested class per name is emitted, so every use of a value object must agree with
    ///         that one class. Recomputing the shape at each use did not guarantee that: the depth limit
    ///         and the cycle guard both depend on the path taken, so <c>Money</c> reached directly and
    ///         <c>Money</c> reached four levels down came out as different shapes, and the second one's
    ///         conversions named members the emitted class did not have.
    ///     </para>
    ///     <para>
    ///         Names are made unique for the same reason: <c>Shop.Money</c> and <c>Billing.Money</c> in one
    ///         entity would otherwise both claim <c>MoneyModel</c>. The second becomes <c>MoneyModel2</c>.
    ///         The model's own name is reserved too, since a nested class may not share its outer class's.
    ///     </para>
    /// </remarks>
    private sealed class ValueObjectCollector(string modelName)
    {
        private readonly Dictionary<string, ModelValueObject> _byType = new(StringComparer.Ordinal);
        private readonly HashSet<string> _names = new(StringComparer.Ordinal) { modelName };

        public List<ModelValueObject> Shapes { get; } = new();

        public ModelValueObject? Of(ITypeSymbol type, int depth, ImmutableHashSet<string> seen)
        {
            // A typed id (`readonly partial record struct CompanyId(int Value)`) is no value object here: the model carries
            // it AS the id, so a select picks a CompanyId from the read face's choices and the write needs no unwrap.
            if (depth >= MaxValueObjectDepth || AggregateShape.ValueObjectTypeOf(type) is not { } named || TypedIdShape.Is(named))
            {
                return null;
            }

            var typeName = named.ToDisplayString(TypeFormat);
            if (seen.Contains(typeName))
            {
                return null;
            }

            if (_byType.TryGetValue(typeName, out var known))
            {
                return known;
            }

            var properties = StoredProperties(named);
            if (properties.Count == 0 || ChooseBuild(named, properties) is not { } choice)
            {
                return null;
            }

            var (build, constructor, writes) = choice;
            var inner = seen.Add(typeName);
            var members = properties
                .Select((p, i) => new ModelValueObjectMember(
                    p,
                    Of(p.Type, depth + 1, inner),
                    build == ModelValueObjectBuild.AccessorMembers ? writes[i] : null))
                .ToList();

            var order = build is ModelValueObjectBuild.Constructor or ModelValueObjectBuild.AccessorConstructor
                ? constructor.Parameters
                    .Select(parameter =>
                        properties.First(p => string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)))
                    .ToList()
                : null;

            var shape = new ModelValueObject(named, UniqueName(named.Name + ModelSuffix), build, constructor, order, members);
            _byType[typeName] = shape;
            Shapes.Add(shape);
            return shape;
        }

        // Stored state only. A computed property (`Display => $"{Amount} {Currency}"`) has neither a setter nor a
        // backing field, so no form can write it and no build strategy below can rebuild it — counting it would
        // make a record's primary constructor one parameter short and drop the whole nested model.
        private static List<IPropertySymbol> StoredProperties(INamedTypeSymbol named) =>
            AggregateShape.ValueBaseOf(named) is not null
                ? AggregateShape.StoredProperties(named).ToList()
                : named.GetMembers().OfType<IPropertySymbol>()
                .Where(static p => !p.IsStatic && !p.IsIndexer &&
                                   p.DeclaredAccessibility == Accessibility.Public &&
                                   p.GetMethod is { DeclaredAccessibility: Accessibility.Public } &&
                                   (p.SetMethod is not null || HasBackingField(p)))
                .ToList();

        // How it is rebuilt from the model, best first. The public shapes are plain C#. The non-public ones — a
        // private constructor, or `{ get; private set; }`, which is what RASK084 steers a value object
        // towards — go through [UnsafeAccessor], so they need a type generated code can name, and a
        // non-generic one: an accessor into a generic type has to be declared generic itself. Anything else
        // is copied across as the value itself, and a form cannot bind into it.
        private static (ModelValueObjectBuild Build, IMethodSymbol Constructor, List<ModelWriteKind?> Writes)? ChooseBuild(
            INamedTypeSymbol named, List<IPropertySymbol> properties)
        {
            // Matched by name AND type: the generated call passes each property's value straight in, so a constructor
            // that parses `string currency` into a `CurrencyCode Currency` would be a CS1503 inside generated code.
            var fullConstructors = named.InstanceConstructors
                .Where(c => c.Parameters.Length == properties.Count &&
                            c.Parameters.All(parameter =>
                                properties.Any(p => string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase) &&
                                                    SameTypeIgnoringNullability(p.Type, parameter.Type))))
                .ToList();
            var parameterless = named.InstanceConstructors.FirstOrDefault(static c => c.Parameters.Length == 0);
            var reachable = !named.IsGenericType && IsNameableFromGeneratedCode(named);
            var writes = properties.Select(WriteKindOf).ToList();

            // Declared from a base record: built only through its generated X.Create, which checks the rules.
            if (AggregateShape.ValueBaseOf(named) is not null && named.InstanceConstructors.FirstOrDefault() is { } primary)
            {
                return (ModelValueObjectBuild.Factory, parameterless ?? primary, writes);
            }

            if (fullConstructors.FirstOrDefault(static c => c.DeclaredAccessibility == Accessibility.Public) is { } open)
            {
                return (ModelValueObjectBuild.Constructor, open, writes);
            }

            if (parameterless is { DeclaredAccessibility: Accessibility.Public } &&
                properties.All(static p => p.SetMethod is { DeclaredAccessibility: Accessibility.Public }))
            {
                return (ModelValueObjectBuild.Initializer, parameterless, writes);
            }

            if (reachable && fullConstructors.Count > 0)
            {
                return (ModelValueObjectBuild.AccessorConstructor, fullConstructors[0], writes);
            }

            if (reachable && parameterless is not null && writes.All(static w => w is not null))
            {
                return (ModelValueObjectBuild.AccessorMembers, parameterless, writes);
            }

            return null;
        }

        private static bool SameTypeIgnoringNullability(ITypeSymbol left, ITypeSymbol right) =>
            SymbolEqualityComparer.Default.Equals(
                left.WithNullableAnnotation(NullableAnnotation.None),
                right.WithNullableAnnotation(NullableAnnotation.None));

        private string UniqueName(string preferred)
        {
            var name = preferred;
            var suffix = 2;
            while (!_names.Add(name))
            {
                name = preferred + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                suffix++;
            }

            return name;
        }
    }

    // ---- symbol helpers -------------------------------------------------------------------------

    /// <summary>Whether every declaration of <paramref name="type" /> is a <c>partial class</c> in source.</summary>
    public static bool IsPartialSourceClass(INamedTypeSymbol type) =>
        type.DeclaringSyntaxReferences.Length > 0 &&
        type.DeclaringSyntaxReferences.All(static r =>
            r.GetSyntax() is ClassDeclarationSyntax c && c.Modifiers.Any(SyntaxKind.PartialKeyword));

    /// <summary>Whether <paramref name="symbol" /> carries the attribute with that full name.</summary>
    public static bool HasAttribute(ISymbol symbol, string fullyQualifiedAttribute) =>
        symbol.GetAttributes().Any(a => string.Equals(a.AttributeClass?.ToDisplayString(), fullyQualifiedAttribute, StringComparison.Ordinal));

    private static bool IsRaskDataType(INamedTypeSymbol? type) =>
        string.Equals(type?.ContainingNamespace?.ToDisplayString(), RaskDataNamespace, StringComparison.Ordinal);

    private static bool IsRaskAuthBase(INamedTypeSymbol type) =>
        type is { Name: "Authenticatable" } && string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Auth", StringComparison.Ordinal);

    private static bool HasBackingField(IPropertySymbol property)
    {
        var definition = property.OriginalDefinition;
        return definition.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, definition));
    }

    private static bool IsNameableFromGeneratedCode(INamedTypeSymbol type)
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

    private static bool IsNavigationOrCollection(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String ||
            type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte })
        {
            return false;
        }

        if (type is INamedTypeSymbol named && TryGetIdType(named, out _))
        {
            return true;
        }

        return type is IArrayTypeSymbol ||
               type.SpecialType == SpecialType.System_Collections_IEnumerable ||
               type.AllInterfaces.Any(static i => i.SpecialType == SpecialType.System_Collections_IEnumerable);
    }
}
