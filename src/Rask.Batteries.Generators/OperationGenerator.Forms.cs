using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// What an entry's request holds for each parameter, as a form's field holds it — a value object of one value as that value —
// with its shape, whether it must be filled, how it is read off the aggregate, and how it is made back into the entry's
// arguments, every refusal under its member (OperationGenerator.Requests.cs writes the request itself).
public sealed partial class OperationGenerator
{
    // Rask.Core's forms, which a request is made with: without them referenced there is none.
    private const string RequestFormsType = "Rask.Core.Forms.IUnsetMembers";
    private const string FailureFqn = "global::Rask.Wire.FieldFailure";
    private const string FailureListFqn = "global::System.Collections.Generic.List<global::Rask.Wire.FieldFailure>";
    private const string TokenFqn = "global::System.Threading.CancellationToken";
    private const string ValidationFqn = "global::Rask.Core.Forms.RaskValidation";
    private const string HiddenFqn = "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]";

    /// <summary>One parameter as a member of the operation's request, or null for a type no form field holds.</summary>
    /// <param name="Property">The field's name: the parameter's, capitalised, as the aggregate names what it sets.</param>
    /// <param name="PropertyType">What the field holds: the parameter's own type, or a value object's one value.</param>
    /// <param name="ValueObject">The value object the field is made into, or null for a value taken as it is.</param>
    /// <param name="Optional">Whether the parameter may be null.</param>
    /// <param name="Required">Whether the field must be filled.</param>
    /// <param name="Text">Whether the value object holds a text.</param>
    /// <param name="Fill">What the aggregate holds for it, read off <c>aggregate</c>, or null when it names nothing alike.</param>
    private sealed record FormField(
        string Property, string PropertyType, string? ValueObject, bool Optional, bool Required, bool Text, string? Fill)
    {
        /// <summary>The <c>Change&lt;T&gt;</c> the parameter is, or null for a value taken as it is.</summary>
        public string? Change { get; init; }

        /// <summary>Whether its value may be taken away: a × in the field (<c>{Property}Cleared</c>).</summary>
        public bool Clearable { get; init; }

        /// <summary>
        ///     The aggregate's property a field never read back keeps when it is left empty — a <c>Secret</c>, a
        ///     <c>Password</c>, an <c>Attachment</c> the operation takes as the plain value — or null. The form hands the
        ///     entry a <see cref="Change" /> of it, which the entry's hidden overload makes the final value of, off the
        ///     loaded aggregate.
        /// </summary>
        public string? Kept { get; init; }

        /// <summary>The aggregate's property whether a value is stored is read off (<c>{Property}Stored</c>), or null.</summary>
        public string? StoredFrom { get; init; }

        /// <summary>The C# of what a control bound to it is told (<c>DriverName.__Field</c>), or null for nothing.</summary>
        public string? Shape { get; init; }

        /// <summary>Whether a value type is held as its nullable twin, and so refused as required when left empty.</summary>
        public bool Lifted { get; init; }

        /// <summary>
        ///     The C# a field nothing fills starts from: the parameter's declared default, or the initializer of the member a
        ///     create writes; null for none.
        /// </summary>
        public string? Default { get; init; }

        /// <summary>The fields of a value object of several values, or null for a field of one value.</summary>
        public FormGroup? Group { get; init; }

        /// <summary>The rows of a list, or null for a field of one value.</summary>
        public FormRows? Rows { get; init; }

        /// <summary>Whether it is a <c>Rask.Storage.Attachment</c>: a file picked into the field, stored with the row.</summary>
        public bool Attachment { get; init; }

        /// <summary>Whether the aggregate gates the member it writes (<c>b.Gated</c>): hidden, and unread, while shut.</summary>
        public bool Gated { get; init; }

        /// <summary>
        ///     The rule of the generated <c>Update</c>'s member it writes, one that carries <c>[Authorize]</c> — the name of
        ///     the operations class's field (<c>__Truck_PriceRule</c>): shown read-only to anyone the rule does not admit,
        ///     whose save keeps the stored value. Null for a field anyone writes.
        /// </summary>
        public string? Locked { get; init; }

        /// <summary>Whether it holds a list of plain values — the ids of links — handed on as it is.</summary>
        public bool Values { get; init; }

        /// <summary>Whether what holds it tracks that it was set, as the initializer it starts at cannot be said again (EntryValue.Unsaid).</summary>
        public bool Unsaid { get; init; }

        /// <summary>Whether a create that leaves it out gives it nothing: it may not be null and starts at no value (EntryValue.Needed).</summary>
        public bool Needed { get; init; }

        /// <summary>
        ///     Whether it is a reference handed on as it is held, null while empty: a <c>Country</c> or a code, which a control picks
        ///     — or a value no form field holds, which the request alone carries (PlainFieldOf): no control.
        /// </summary>
        public bool Plain { get; init; }

        /// <summary>
        ///     The <c>[Display]</c> the field's property carries, written out — the parameter's, else the aggregate
        ///     property's it writes — so its label, its help and every message about it say what the domain named it.
        /// </summary>
        public string? Naming { get; init; }

        /// <summary>Whether it is a plain text that may not be left blank: an account's name, a new one's password.</summary>
        public bool Filled { get; init; }

        /// <summary>Whether it is a list of ids a written entry is handed, in the list type its parameter declares.</summary>
        public bool Listed { get; init; }

        /// <summary>Whether its values are a set the store gives back in any order: another order of them is no change.</summary>
        public bool AnyOrder { get; init; }

        /// <summary>
        ///     Whether it holds a secret or a password: never read off the aggregate, never written as JSON, and on an update a
        ///     blank one says nothing.
        /// </summary>
        public bool Secret { get; init; }
    }

    private static FormField? FieldOf(EntryValue value, INamedTypeSymbol aggregate)
    {
        var request = RequestName(aggregate.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), value.Operation);
        FormField? field;
        if (value.Ids is { } ids)
        {
            field = IdsFieldOf(value, ids);
        }
        else if (value.Rows is not null)
        {
            field = RowsFieldOf(value, aggregate, request);
        }
        else if (GivenIdListOf(value) is { } id)
        {
            field = GivenIdsFieldOf(value, id, aggregate);
        }
        else
        {
            field = ParameterFieldOf(value, aggregate) ?? GroupFieldOf(value, aggregate, request) ?? RowsFieldOf(value, aggregate, request);
        }

        if (field is not null && DisplayedBy(value, aggregate) is { } display)
        {
            field = field with { Naming = DisplaySource.Written(display) };
        }

        if (field is not null && value.Unsaid)
        {
            field = field with { Unsaid = true };
        }

        // The mapping keeps or starts a list nothing was said of; a parameter that takes one says itself whether it may be left out.
        if (field is not null && value.Needed && (field is { Rows: null, Values: false } || value.Defaulted is not null))
        {
            field = field with { Needed = true };
        }

        // A list no save leaves empty: said with the form's other required fields, not by the save alone.
        if (field is { Rows: not null } or { Values: true } && HasManyShape.HoldsOne(ListWrittenBy(value, aggregate)))
        {
            field = field with { Required = true, Needed = field.Needed || value.Defaulted is null };
        }

        if (field is { Rows: null, Values: false } && LockedRule(value, aggregate) is { } locked)
        {
            field = field with { Locked = locked };
        }

        return field is { Rows: null } && GatedNames(aggregate).Contains(field.Property) ? field with { Gated = true } : field;
    }

    // The type of the aggregate's list a value writes: the member it is made from, or the one a parameter is named after.
    private static ITypeSymbol? ListWrittenBy(EntryValue value, INamedTypeSymbol aggregate) =>
        value.Annotated is IPropertySymbol made ? made.Type : KeptAs(aggregate, Capitalised(value.Name))?.Type;

    // The member of the aggregate a value is written to, as far as its name says.
    private static IPropertySymbol? WrittenTo(EntryValue value, INamedTypeSymbol aggregate) =>
        GivenIdListOf(value) is null ? PropertyNamed(aggregate, Capitalised(value.Name)) : KeptAs(aggregate, Capitalised(value.Name));

    // A value of the generated Update made from a member that carries [Authorize]: the field its rule is kept in, which the
    // Update's write of it asks (DefaultBuilder.Guarded). A written operation's parameter is the author's to check.
    private static string? LockedRule(EntryValue value, INamedTypeSymbol aggregate) =>
        string.Equals(value.Operation, UpdateName, StringComparison.Ordinal) &&
        value.Annotated is IPropertySymbol property &&
        AggregateShape.IsAggregate(property.ContainingType) &&
        RuleOn(property) is { Grants.Count: > 0 }
            ? "__" + aggregate.Name + "_" + property.Name + "Rule"
            : null;

    // The [Display] a value is named by: its own — the parameter's, or the property a default entry is made from — else
    // that of the aggregate's property of its name, which the entry writes (`VehicleId vehicle` → `Vehicle`).
    private static AttributeData? DisplayedBy(EntryValue value, INamedTypeSymbol aggregate) =>
        DisplaySource.DisplayOf(value.Annotated)
        ?? DisplaySource.DisplayOf(WrittenTo(value, aggregate));

    // A list of links as the ids each names: a field that holds a list of ids (a multiple select), filled from the links.
    private static FormField IdsFieldOf(EntryValue value, IdList ids) =>
        new(Capitalised(value.Name), "global::System.Collections.Generic.List<" + ids.Element + ">", null, Optional: false, Required: false, Text: false, ids.Fill)
        {
            Values = true,
            AnyOrder = true,
        };

    // The id a parameter is a list of — `IReadOnlyList<ShelfId> shelves` — or null for a parameter that is none.
    private static ITypeSymbol? GivenIdListOf(EntryValue value) =>
        value.Annotated is IParameterSymbol && ListOf(value.Type) is { } element &&
        element.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T && (IsTypedId(element) || TypedIdShape.IsImplied(element))
            ? element
            : null;

    // What a list type a row list may be handed as holds, or null for any other type.
    private static ITypeSymbol? ListOf(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol { Rank: 1 } array => array.ElementType,
        INamedTypeSymbol { TypeArguments.Length: 1 } list when RowLists.Contains(list.OriginalDefinition.ToDisplayString()) => list.TypeArguments[0],
        _ => null,
    };

    // A list of ids a step or an opener is handed: one field that holds them, as a list of links is (a pillbox, a multiple
    // select), read off what the aggregate keeps under that name. One it cannot be read off is not guessed at — the form
    // would open empty and its save clear it — so its entry takes no request.
    private static FormField? GivenIdsFieldOf(EntryValue value, ITypeSymbol id, INamedTypeSymbol aggregate)
    {
        var property = Capitalised(value.Name);
        var kept = KeptAs(aggregate, property);
        var fill = kept is null ? null : IdsReadOff(aggregate, kept, id);
        if (kept is not null && fill is null && !MakesANew(value))
        {
            return null;
        }

        return new FormField(property, "global::System.Collections.Generic.List<" + id.ToDisplayString(TypeFormat) + ">", null, Optional: false, Required: false, Text: false, fill)
        {
            Values = true,
            Listed = true,
            AnyOrder = kept is not null && BelongsToShape.ManyTargetOf(kept.Type) is not null,
        };
    }

    // Whether the value is handed to what makes a new aggregate: nothing is stored to read it off, so nothing is lost.
    private static bool MakesANew(EntryValue value) => value.Annotated is IParameterSymbol { ContainingSymbol: IMethodSymbol { IsStatic: true } };

    // The C# that reads a list of ids off the member that keeps it — the ids themselves, references (BelongsToMany), or parts
    // each naming one — or null where it holds none of that type, or none generated code reaches.
    private static string? IdsReadOff(INamedTypeSymbol aggregate, IPropertySymbol kept, ITypeSymbol id)
    {
        if (kept.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
        {
            return null;
        }

        if (BelongsToShape.ManyTargetOf(kept.Type) is { } target)
        {
            return AggregateShape.TryGetIdType(target, out var key) && key is not null && SameId(key, id) ? ReferencedIds(kept.Name, id.ToDisplayString(TypeFormat)) : null;
        }

        if (ListElementOf(kept.Type) is { } element && SameId(element, id))
        {
            return "[.. aggregate." + kept.Name + "]";
        }

        return ChildrenOf(aggregate, kept.Name) is { } child && IdNamedBy(child, id) is { } named
            ? "[.. global::System.Linq.Enumerable.Select(aggregate." + kept.Name + ", static __c => " + named + ")]"
            : null;
    }

    // An id nobody declared is a name that binds to nothing here, and two of one name are the same id.
    private static bool SameId(ITypeSymbol left, ITypeSymbol right) =>
        Same(left, right) || (TypedIdShape.IsImplied(left) && TypedIdShape.IsImplied(right) && string.Equals(left.Name, right.Name, StringComparison.Ordinal));

    // `[.. aggregate.Lamps → their ids]`: the ids a list of references holds.
    private static string ReferencedIds(string list, string id) =>
        "[.. global::System.Linq.Enumerable.Select(aggregate." + list + ", static __r => (" + id + ")__r.Key!)]";

    // The aggregate's member a list of ids is kept in: of its name (`shelves` → Shelves), a list it is the ids of as a form
    // names one (`shelfIds` → Shelves), or one of the ids it lists (`shelves` → ShelfIds).
    private static IPropertySymbol? KeptAs(INamedTypeSymbol aggregate, string property) =>
        PropertyNamed(aggregate, property) ??
        GeneratedModelShape.Properties(aggregate).FirstOrDefault(p =>
            !p.IsStatic && ListElementOf(p.Type) is not null &&
            (string.Equals(FormListName.Ids(p.Name), property, StringComparison.Ordinal) || string.Equals(p.Name, FormListName.Ids(property), StringComparison.Ordinal)));

    // The member a list a step is handed is named as and cannot be read off, for which it gets no request; null for any other.
    private static IPropertySymbol? UnreadListOf(EntryValue value, INamedTypeSymbol aggregate) =>
        !MakesANew(value) && ListOf(value.Type) is not null && KeptAs(aggregate, Capitalised(value.Name)) is { } kept &&
        (GivenIdListOf(value) is not null || BelongsToShape.ManyTargetOf(kept.Type) is not null)
            ? kept
            : null;

    // The C# that reads the one id of that type a child row holds — as an id, or as what it belongs to; null for none, or two.
    private static string? IdNamedBy(INamedTypeSymbol child, ITypeSymbol id)
    {
        var named = child.GetMembers().OfType<IPropertySymbol>()
            .Where(static p => p is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public or Accessibility.Internal })
            .Select(p => FillOf(p, "__c", id, null, nullable: false))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return named.Count == 1 ? named[0] : null;
    }

    // The members the aggregate's static Configure gates — `b.Gated(x => x.Card, Module.Cards)` — read as written.
    private static HashSet<string> GatedNames(INamedTypeSymbol aggregate)
    {
        var gated = new HashSet<string>(StringComparer.Ordinal);
        foreach (var syntax in aggregate.GetMembers("Configure").OfType<IMethodSymbol>()
                     .Where(static m => m.IsStatic)
                     .SelectMany(static m => m.DeclaringSyntaxReferences)
                     .Select(static r => r.GetSyntax()))
        {
            foreach (var call in syntax.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>())
            {
                if (call is
                    {
                        Expression: Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Gated" },
                        ArgumentList.Arguments.Count: > 0,
                    } &&
                    call.ArgumentList.Arguments[0].Expression is Microsoft.CodeAnalysis.CSharp.Syntax.LambdaExpressionSyntax
                    {
                        Body: Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax member,
                    })
                {
                    gated.Add(member.Name.Identifier.ValueText);
                }
            }
        }

        return gated;
    }

    // `GeneratedGates.IsShut(typeof(Driver), "Card")`: whether the member a gated field writes is shut for the work in flight.
    private static string ShutCall(OperatedAggregate aggregate, FormField field) =>
        "global::Rask.Data.GeneratedGates.IsShut(typeof(" + aggregate.FullyQualifiedName + "), " + SymbolDisplay.FormatLiteral(field.Property, quote: true) + ")";

    private static FormField? ParameterFieldOf(EntryValue parameter, INamedTypeSymbol aggregate)
    {
        // Change<T>: an empty field keeps the value, so nothing is read into it; a nullable T may be cleared too.
        if (parameter.Type is INamedTypeSymbol { Name: "Change", TypeArguments.Length: 1, ContainingNamespace: { Name: "Values", ContainingNamespace.Name: "Rask" } } change)
        {
            var held = change.TypeArguments[0];
            var clearable = held.NullableAnnotation == NullableAnnotation.Annotated ||
                            held.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
            var bare = held is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                ? nullable.TypeArguments[0]
                : held.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
            if (ValueFieldOf(parameter, bare, aggregate) is not { } field)
            {
                return null;
            }

            var storedFrom = clearable ? StoredProperty(aggregate, parameter.Name, bare) : null;
            return field with
            {
                PropertyType = Optionally(field.PropertyType),
                Optional = true,
                Required = false,
                Lifted = false,
                Fill = null,
                Change = change.ToDisplayString(TypeFormat),
                Clearable = clearable,
                StoredFrom = storedFrom,
            };
        }

        // A secret, a password or a file the operation takes as it is, over the aggregate's property of its name: the field
        // starts empty and keeps what is stored, the form handing the entry a Change of it.
        if (KeptProperty(parameter, aggregate) is { } kept)
        {
            var bare = parameter.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
            var clearable = parameter.Optional;
            if (ValueFieldOf(parameter, bare, aggregate) is not { } field)
            {
                return null;
            }

            var changeOf = "global::Rask.Values.Change<" + bare.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + (clearable ? "?" : "") + ">";
            return field with
            {
                PropertyType = Optionally(field.PropertyType),
                Optional = true,
                Required = false,
                Lifted = false,
                Fill = null,
                Change = changeOf,
                Clearable = clearable,
                Kept = kept,
                StoredFrom = clearable ? kept : null,
            };
        }

        return ValueFieldOf(parameter, parameter.Type, aggregate);
    }

    // A stored value no form field holds — a record of several values that derives from no Value, a class — held by the
    // request as it is: no control is drawn for it, but the generated CreateRequest and UpdateRequest still carry it, filled from the aggregate, refused as required when left null and the value may not be.
    private static FormField? PlainFieldOf(EntryValue value, INamedTypeSymbol aggregate)
    {
        // A secret or a password is never carried as it is: it would be read off the aggregate into the request.
        if (value.Ids is not null || value.Rows is not null || value.Type.IsValueType ||
            AggregateShape.IsKeptUnread(value.Type) || AggregateShape.IsHashedValue(value.Type) ||
            value.Type is INamedTypeSymbol { Name: "Change", TypeArguments.Length: 1 })
        {
            return null;
        }

        var property = Capitalised(value.Name);
        var optional = value.Optional || value.Type.NullableAnnotation == NullableAnnotation.Annotated;
        var declared = value.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(TypeFormat);
        var held = aggregate.GetMembers(property).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic);
        var fill = held is not null && Same(held.Type, value.Type)
            ? "aggregate." + held.Name
            : null;
        return new FormField(property, Optionally(declared), null, optional, Required: !optional, Text: false, fill)
        {
            Plain = true,
            Default = value.StartsFrom,
            Unsaid = value.Unsaid,
            Needed = value.Needed,
        };
    }

    // The aggregate's property a parameter of a step keeps when its field is left empty: one of its name and type, for a
    // Secret, a Password or an Attachment — none for a factory, which has nothing stored to keep.
    private static string? KeptProperty(EntryValue parameter, INamedTypeSymbol aggregate)
    {
        if (parameter.Annotated is not IParameterSymbol { ContainingSymbol: IMethodSymbol { IsStatic: false } } ||
            !(AggregateShape.IsKeptUnread(parameter.Type) || IsAttachment(parameter.Type)))
        {
            return null;
        }

        // Only over a property alike in whether it may be empty: a required file over one that may hold none is a field
        // that must be filled, not one that keeps nothing.
        return StoredProperty(aggregate, parameter.Name, parameter.Type) is { } kept &&
               PropertyNamed(aggregate, kept) is { } held &&
               IsNullable(held.Type, held.NullableAnnotation) == parameter.Optional
            ? kept
            : null;
    }

    private static bool IsNullable(ITypeSymbol type, NullableAnnotation annotation) =>
        annotation == NullableAnnotation.Annotated || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    // The aggregate's property of the parameter's name and type, whose value the form says is stored, or null for none.
    private static string? StoredProperty(INamedTypeSymbol aggregate, string parameter, ITypeSymbol type) =>
        PropertyNamed(aggregate, Capitalised(parameter.TrimStart('@'))) is { } held && Same(Bare(held.Type), Bare(type)) ? held.Name : null;

    // What the form holds a parameter as, and hands its entry: a Change of a value it keeps unread, else the parameter's own type.
    private static string FormType(OperationParameter parameter) =>
        parameter.Field is { Kept: not null, Change: { } change } ? change : parameter.Type;

    private const string UploadFqn = "global::Rask.Values.Upload";

    private const string AttachmentFqn = "global::Rask.Storage.Attachment";

    // The picked file handed on as a save the row stores, a refusal of the store told under `name`.
    private static string AttachmentOf(string picked, string name) =>
        AttachmentFqn + ".Of(global::Rask.Storage.Files.Save(" + picked + ".OpenRead(), " + picked + ".Name), " + name + ")";

    private static bool IsAttachment(ITypeSymbol type) =>
        type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is INamedTypeSymbol { Name: "Attachment", Arity: 0, ContainingType: null } named &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Storage", StringComparison.Ordinal);

    private static string Optionally(string type) => type.EndsWith("?", StringComparison.Ordinal) ? type : type + "?";

    private static FormField? ValueFieldOf(EntryValue parameter, ITypeSymbol parameterType, INamedTypeSymbol aggregate)
    {
        var property = Capitalised(parameter.Name);
        var optional = parameter.Optional || parameterType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        // A file: the field holds what the reader picked, and the operation is given it as an attachment to store.
        if (IsAttachment(parameterType))
        {
            // The mapped Update keeps the stored file while none is picked, so there its field may be left empty.
            var kept = parameter.Annotated is IPropertySymbol && string.Equals(parameter.Operation, UpdateName, StringComparison.Ordinal);
            return new FormField(property, UploadFqn + "?", null, optional, Required: !optional && !kept, Text: false, Fill: null) { Attachment = true };
        }

        // Declared on the aggregate or a base of it: a given key is its Aggregate base's Id.
        var held = PropertyNamed(aggregate, property);
        // A declared default (`int count = 3`) is what the field starts from where nothing is read into it; a null one is empty.
        var field = MemberField(property, parameterType, optional, held, "aggregate", lift: true);
        // What the parameter's own attributes say of its field: `[DataType(DataType.Date)] WallMoment? at` is a day.
        if (field is not null)
        {
            var value = parameterType is INamedTypeSymbol named && OneValueOf(named) is { } inner ? inner : parameterType;
            field = field with { Shape = FieldShapeHints.Annotated(parameter.Annotated, value, field.Shape) };
        }

        return field is null ? null : StartedOf(field, parameterType, parameter);
    }

    // The field starting from `start`, the C# of what the member it writes starts at: a value object's field from its one value.
    private static FormField StartedOf(FormField field, ITypeSymbol type, EntryValue value) =>
        BlankOf(field, value) is { } blank ? field with { Default = blank } : Started(field, type, value.StartsFrom);

    private static FormField Started(FormField field, ITypeSymbol type, string? start) =>
        field with { Default = start is null || field.ValueObject is null ? start : "(" + start + ")." + OneValueMember((INamedTypeSymbol)type) };

    // The one value a value object holds: the positional parameter of one declared from Text, Number, Integer, Day,
    // Moment or FileValue (its Upload), or of a one-member `record YardSize(int Value) : Value` — whose value is one a field holds as it is.
    private static ITypeSymbol? OneValueOf(INamedTypeSymbol type) =>
        AggregateShape.DeclaredValueBaseOf(type) switch
        {
            "Text" or "Number" or "Integer" or "Day" or "Moment" or "FileValue" => PositionalValueOf(type),
            _ when AggregateShape.IsSecretKind(type) => PositionalValueOf(type),
            "Value" when AggregateShape.HoldsOneValue(type) && PositionalValueOf(type) is { } held && IsFormValue(held) => held,
            _ => null,
        };

    private static ITypeSymbol? PositionalValueOf(INamedTypeSymbol type) =>
        type.InstanceConstructors
            .Where(c => c.Parameters.Length == 1 && !SymbolEqualityComparer.Default.Equals(c.Parameters[0].Type, type))
            .Select(static c => c.Parameters[0].Type)
            .FirstOrDefault();

    // Only the bases a control is drawn for declare what it is told (`__Field`); a `: Value` one declares nothing.
    private static bool DeclaresShape(INamedTypeSymbol type) =>
        AggregateShape.DeclaredValueBaseOf(type) is "Text" or "Number" or "Integer" or "Day" or "Moment" or "FileValue" || AggregateShape.IsSecretKind(type);

    // A value a field holds as it is: text, a number, a day, a bool, an enum, an id — any value type, and a string — or a
    // reference named by its code.
    private static bool IsFormValue(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_String || type.IsValueType || type.TypeKind == TypeKind.Error || IsCodeValue(type);

    // A value of a fixed set that is a reference, picked in a select, posted and written in JSON as its code: a Country, a
    // Currency, a Culture, or a code of the app's own (`record PackageType : Code`).
    private static bool IsCodeValue(ITypeSymbol type) => AggregateShape.IsIsoCode(type) || AggregateShape.IsCode(type);

    private static string Capitalised(string name) =>
        name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);

    // The aggregate's requests, nested in it, and what reads, checks and runs them — or null for one with none.
    private static string? RenderForms(OperatedAggregate aggregate)
    {
        var requested = Requested(aggregate);
        if (requested.Count == 0)
        {
            return null;
        }

        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        if (aggregate.Namespace is { } ns)
        {
            s.Append("namespace ").Append(ns).AppendLine(";");
        }

        s.AppendLine();
        AppendRequests(s, aggregate, requested);
        s.Append("/// <summary>What the requests of <c>").Append(aggregate.Name).AppendLine("</c>'s entries are read, checked and run with.</summary>");
        s.AppendLine(HiddenFqn);
        s.Append(aggregate.Accessibility).Append(" static class ").Append(aggregate.Name).AppendLine("OperationForms");
        s.AppendLine("{");
        AppendRegistrations(s, aggregate, requested);
        foreach (var operation in requested)
        {
            AppendShapesAndRequired(s, operation);
        }

        AppendShapeHelpers(s, requested);
        AppendRequestMembers(s, aggregate, requested);
        s.AppendLine("}");
        AppendModelEntries(s, aggregate, requested);
        return s.ToString();
    }

    // The helpers a shape above is written with, once each: a range's end, a value object's lengths its attributes tighten.
    private static void AppendShapeHelpers(StringBuilder s, List<Operation> requested)
    {
        var shapes = requested
            .SelectMany(static o => o.Parameters.Select(static p => HeldField(p)!))
            .SelectMany(static f => (f.Group?.Members ?? f.Rows?.Members ?? new EquatableArray<FormField>([])).Append(f))
            .SelectMany(static f => (f.Group?.Members ?? new EquatableArray<FormField>([])).Append(f))
            .Select(static f => f.Shape)
            .OfType<string>()
            .ToList();
        if (shapes.Exists(static shape => shape.StartsWith(EndOf, StringComparison.Ordinal)))
        {
            AppendEndOf(s);
        }
    }

    private static void AppendRegistrations(StringBuilder s, OperatedAggregate aggregate, List<Operation> requested)
    {
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        // A request's members are bound and its refusals placed by reflection over its public properties, as a model's are.
        var requests = requested.SelectMany(o => NestedModelNames(o).Select(n => RequestName(aggregate, o) + "." + n.Model).Prepend(RequestName(aggregate, o)));
        foreach (var type in requests)
        {
            s.Append("    [global::System.Diagnostics.CodeAnalysis.DynamicDependency(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties, typeof(")
                .Append(type).AppendLine("))]");
        }

        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        foreach (var operation in requested)
        {
            AppendRequestRegistrations(s, aggregate, operation);
        }

        s.AppendLine("    }");
        s.AppendLine();
    }

    // The members under an [Authorize] of their own: shown read-only to whom it does not admit, whose save keeps what is stored.
    private static void AppendReadOnlyRegistration(StringBuilder s, OperatedAggregate aggregate, Operation operation, string model)
    {
        var locked = operation.Parameters.Select(static p => HeldField(p)!).Where(static f => f.Locked is not null).ToList();
        if (locked.Count > 0)
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterReadOnlyFields(typeof(").Append(model).Append("), static property => property switch { ")
                .Append(string.Join(", ", locked.Select(f => SymbolDisplay.FormatLiteral(f.Property, quote: true) + " => !global::Rask.Data.GeneratedOperations.Admits(" +
                                                             OperationsClass(aggregate) + "." + f.Locked + ")")))
                .AppendLine(", _ => false });");
        }
    }

    // A value object of several values that may be absent: nothing in its group is required until one is filled.
    private static void AppendOptionalRegistrations(StringBuilder s, string input, Operation operation)
    {
        var optional = operation.Parameters.Select(static p => HeldField(p)!).Where(static f => f is { Group: not null, Optional: true }).ToList();
        if (optional.Count > 0)
        {
            s.Append("        ").Append(ValidationFqn).Append(".RegisterOptionalFields(typeof(").Append(input).Append("), static property => property is ")
                .Append(string.Join(" or ", optional.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true)))).AppendLine(");");
        }

        foreach (var rows in operation.Parameters.Select(static p => HeldField(p)!.Rows).OfType<FormRows>())
        {
            var optionalGroups = rows.Members.Where(static m => m is { Group: not null, Optional: true }).ToList();
            if (optionalGroups.Count > 0)
            {
                s.Append("        ").Append(ValidationFqn).Append(".RegisterOptionalFields(typeof(").Append(input).Append('.').Append(rows.Model)
                    .Append("), static property => property is ")
                    .Append(string.Join(" or ", optionalGroups.Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true)))).AppendLine(");");
            }
        }
    }

    // The property a field is held in; one that sets `flag` too when it is told of being set (OperationGenerator.SetMembers.cs).
    private static void AppendProperty(StringBuilder s, string indent, FormField field, string summary, string? flag = null)
    {
        s.Append(indent).Append("/// <summary>").Append(summary).AppendLine("</summary>");
        if (field.Naming is { } naming)
        {
            s.Append(indent).AppendLine(naming);
        }

        if (field.Secret)
        {
            // Read from JSON — a sign-up form's body — and never written to it: not in a response, a log's payload or a cache.
            s.Append(indent).AppendLine("[global::System.Text.Json.Serialization.JsonIgnore(Condition = global::System.Text.Json.Serialization.JsonIgnoreCondition.WhenWriting)]");
        }

        // `Address = null` is a group with nothing in it, so a control may still be bound to a member of it.
        var grouped = field.Group is not null;
        var given = grouped ? "value ?? new()" : "value";
        if (grouped)
        {
            s.Append(indent).AppendLine("[global::System.Diagnostics.CodeAnalysis.AllowNull]");
        }

        var told = flag is null ? "" : " " + flag + " = " + TellsOf(field) + ";";
        s.Append(indent).Append("public ").Append(field.PropertyType).Append(' ').Append(field.Property)
            .Append(flag is null && !grouped ? " { get; set; }" : " { get; set { field = " + given + ";" + told + " } }");
        if (field.Default is { } start)
        {
            s.Append(" = ").Append(start).Append(';');
        }
        else if (field.Group is not null)
        {
            s.Append(" = new();");
        }
        else if (field.Rows is not null || field.Values)
        {
            s.Append(" = [];");
        }
        else if (field.Text && !field.PropertyType.EndsWith("?", StringComparison.Ordinal))
        {
            s.Append(" = \"\";");
        }

        s.AppendLine();
        s.AppendLine();
    }

    // Whether a value set says anything: a secret typed and taken out again says nothing, as one never typed does.
    private static string TellsOf(FormField field) => field.Secret ? "!string.IsNullOrWhiteSpace(value)" : "true";

    private static string Outs(Operation operation) =>
        string.Concat(operation.Parameters.Select(static p => ", out var " + Argument(p)));

    // What the generated reader, submit and rules name a parameter's made value (`__p_field`): no name a person writes,
    // so a parameter named `field`, `model`, `input`, `failures` or `operation` shadows none they declare themselves.
    private static string Argument(OperationParameter parameter) => "__p_" + parameter.Name.TrimStart('@');

    // The members made into the operation's arguments: each value object through its rules, every refusal collected.
    private static void AppendReader(StringBuilder s, OperatedAggregate aggregate, Operation operation, string request)
    {
        s.AppendLine();
        s.Append("    private static bool ").Append(operation.Name).Append("Read(").Append(request).Append(" input, ").Append(FailureListFqn).Append(" failures");
        foreach (var parameter in operation.Parameters)
        {
            s.Append(", out ").Append(FormType(parameter)).Append(' ').Append(Argument(parameter));
        }

        s.AppendLine(")");
        s.AppendLine("    {");
        foreach (var parameter in operation.Parameters)
        {
            var field = HeldField(parameter)!;
            // A gated field is not shown while its gate is shut, so what it holds is not read: kept, or nothing.
            var made = UnlessUnfilled(operation, field, Made(operation, field));
            if (field.Gated)
            {
                var kept = field.Change is { } change ? change + ".Keep" : "default!";
                made = ShutCall(aggregate, field) + " ? " + kept + " : " + made;
            }

            s.Append("        ").Append(Argument(parameter)).Append(" = ").Append(made).AppendLine(";");
        }

        s.AppendLine("        return failures.Count == 0;");
        s.AppendLine("    }");

        foreach (var field in operation.Parameters.Select(static p => HeldField(p)!))
        {
            if (field.Group is not null)
            {
                AppendGroupMade(s, request, operation, field);
            }
            else if (field.Rows is not null)
            {
                AppendRowsMade(s, request, operation, field);
            }
        }
    }

    private static string Made(Operation operation, FormField field)
    {
        var name = SymbolDisplay.FormatLiteral(field.Property, quote: true);
        var given = Held("input", field);
        if (field.Group is not null)
        {
            return operation.Name + field.Property + "Made(" + given + ", " + name + ", failures)" + (field.Optional ? "" : "!");
        }

        // A JSON body may name the list null: a list of none.
        if (field.Listed)
        {
            return "[.. " + OneOrMore(field, given, name) + " ?? []]";
        }

        if (field.Rows is not null)
        {
            return "[.. " + operation.Name + field.Property + "Made(" + OneOrMore(field, given, name) + (field.Required ? "!" : "") + ", " + name + ", failures)]";
        }

        // The list of a generated Create or Update.
        if (field is { Values: true, Required: true })
        {
            return OneOrMore(field, given, name);
        }

        return field.Change is { } change ? ChangeMade(field, change) : MadeFrom(field, given, name);
    }

    // The list handed on as it is; one that may not be empty is refused as required when it is.
    private static string OneOrMore(FormField field, string given, string name) =>
        field.Required ? "global::Rask.Data.GeneratedOperations.Filled(" + given + ", " + name + ", failures)" : given;

    // A × clicked clears, whatever was typed; an empty field keeps; a value typed in is set, made through its value
    // object's rules.
    private static string ChangeMade(FormField field, string change)
    {
        var given = "input." + field.Property;
        var name = SymbolDisplay.FormatLiteral(field.Property, quote: true);
        var cleared = field.Clearable ? "input." + field.Property + "Cleared ? " + change + ".Clear : " : "";
        var rest = change + ".Keep";
        var value = field.Text ? given + "!" : "__" + field.Property;
        var made = value;
        if (field.ValueObject is { } valueObject)
        {
            made = "global::Rask.Data.GeneratedOperations.Given(() => " + valueObject + ".Create(" + value + ", " + name + "), failures)!";
        }
        else if (field.Attachment)
        {
            made = AttachmentOf(value, name);
        }

        var filled = field.Text ? "!string.IsNullOrWhiteSpace(" + given + ")" : given + " is { } __" + field.Property;
        return cleared + "(" + filled + " ? " + change + ".Set(" + made + ") : " + rest + ")";
    }

    // Per model — the form's own, and each group's and each row's — what each field is told and which must be filled.
    private static void AppendShapesAndRequired(StringBuilder s, Operation operation)
    {
        var fields = operation.Parameters.Select(static p => HeldField(p)!).ToList();
        AppendShapesAndRequired(s, operation.Name, fields);
        foreach (var field in fields)
        {
            if ((field.Group?.Members ?? field.Rows?.Members) is { } members)
            {
                AppendShapesAndRequired(s, operation.Name + field.Property, [.. members]);
            }

            foreach (var (key, member) in RowGroups(operation.Name, field))
            {
                AppendShapesAndRequired(s, key, [.. member.Group!.Members]);
            }
        }
    }

    private static void AppendShapesAndRequired(StringBuilder s, string key, List<FormField> fields)
    {
        s.AppendLine();
        s.Append("    private static ").Append(FieldShapeFqn).Append("? ").Append(key).AppendLine("ShapeOf(string property) =>");
        s.AppendLine("        property switch");
        s.AppendLine("        {");
        foreach (var field in fields.Where(static f => f.Shape is not null))
        {
            s.Append("            ").Append(SymbolDisplay.FormatLiteral(field.Property, quote: true)).Append(" => ").Append(field.Shape).AppendLine(",");
        }

        s.AppendLine("            _ => null,");
        s.AppendLine("        };");
        s.AppendLine();
        s.Append("    private static bool ").Append(key).AppendLine("Required(string property) =>");
        var required = fields.Where(static f => f.Required).Select(static f => SymbolDisplay.FormatLiteral(f.Property, quote: true)).ToList();
        s.Append("        ").Append(required.Count == 0 ? "false" : "property is " + string.Join(" or ", required)).AppendLine(";");
    }
}
