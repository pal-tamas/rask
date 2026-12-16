using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Each parameter of an entry as a member of its request (`Supply.ChangeRequest`): what it holds — a value as it is, a value
// object of one value as that value, a value object of several values as a group, a list as rows — what fills it from the
// stored aggregate, what a control bound to it is told, and whether it must be filled.
public sealed partial class OperationGenerator
{
    // What tells Rask.Core's forms are there, which a request's members are bound and refused through.
    private const string UnsetMembersType = "Rask.Core.Forms.IUnsetMembers";
    private const string FailureFqn = "global::Rask.Wire.FieldFailure";
    private const string FailureListFqn = "global::System.Collections.Generic.List<global::Rask.Wire.FieldFailure>";
    private const string TokenFqn = "global::System.Threading.CancellationToken";
    private const string ValidationFqn = "global::Rask.Core.Forms.RaskValidation";
    private const string HiddenFqn = "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]";

    /// <summary>One parameter as a member of the operation's request, or null for a type no field holds.</summary>
    /// <param name="Property">The field's name: the parameter's, capitalised, as the aggregate names what it sets.</param>
    /// <param name="PropertyType">What the field holds: the parameter's own type, or a value object's one value.</param>
    /// <param name="ValueObject">The value object the field is made into, or null for a value taken as it is.</param>
    /// <param name="Optional">Whether the parameter may be null.</param>
    /// <param name="Required">Whether the field must be filled.</param>
    /// <param name="Text">Whether the value object holds a text.</param>
    /// <param name="Fill">
    ///     What the aggregate holds for it, read off <c>aggregate</c> — a group's or a list's rows built as the request's own
    ///     nested types — or null when it names nothing alike.
    /// </param>
    private sealed record FormField(
        string Property, string PropertyType, string? ValueObject, bool Optional, bool Required, bool Text, string? Fill)
    {
        /// <summary>The <c>Change&lt;T&gt;</c> the parameter is, or null for a value taken as it is.</summary>
        public string? Change { get; init; }

        /// <summary>Whether its value may be taken away: a × in the field (<c>{Property}Cleared</c>).</summary>
        public bool Clearable { get; init; }

        /// <summary>
        ///     The aggregate's property a field never read back keeps when it is left empty — a <c>Secret</c>, a
        ///     <c>Password</c>, an <c>Attachment</c> the operation takes as the plain value — or null. The request hands
        ///     the entry a <see cref="Change" /> of it, which the entry's hidden overload makes the final value of, off the
        ///     loaded aggregate.
        /// </summary>
        public string? Kept { get; init; }

        /// <summary>The aggregate's property whether a value is stored is read off (<c>{Property}Stored</c>), or null.</summary>
        public string? StoredFrom { get; init; }

        /// <summary>The C# of what a control bound to it is told (<c>DriverName.__Field</c>), or null for nothing.</summary>
        public string? Shape { get; init; }

        /// <summary>Whether a value type is held as its nullable twin, and so refused as required when left empty.</summary>
        public bool Lifted { get; init; }

        /// <summary>The C# a field nothing fills starts from: the parameter's declared default, or null for none.</summary>
        public string? Default { get; init; }

        /// <summary>The fields of a value object of several values, or null for a field of one value.</summary>
        public FormGroup? Group { get; init; }

        /// <summary>The rows of a list, or null for a field of one value.</summary>
        public FormRows? Rows { get; init; }

        /// <summary>Whether it is a <c>Rask.Storage.Attachment</c>: a file picked into the field, stored with the row.</summary>
        public bool Attachment { get; init; }

        /// <summary>Whether the aggregate gates the member it writes (<c>b.Gated</c>): hidden, and unread, while shut.</summary>
        public bool Gated { get; init; }

        /// <summary>Whether it holds a list of plain values — the ids of links — handed on as it is.</summary>
        public bool Values { get; init; }

        /// <summary>Whether it is a value no form field holds, carried by the request as it is (PlainFieldOf): no control is drawn for it.</summary>
        public bool Plain { get; init; }

        /// <summary>
        ///     The <c>[Display]</c> the field's property carries, written out — the parameter's, else the aggregate
        ///     property's it writes — so its label, its help and every message about it say what the domain named it.
        /// </summary>
        public string? Naming { get; init; }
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
        else
        {
            field = ParameterFieldOf(value, aggregate) ?? GroupFieldOf(value, aggregate, request) ?? RowsFieldOf(value, aggregate, request);
        }

        if (field is not null && DisplayedBy(value, aggregate) is { } display)
        {
            field = field with { Naming = DisplaySource.Written(display) };
        }

        return field is { Rows: null } && GatedNames(aggregate).Contains(field.Property) ? field with { Gated = true } : field;
    }

    // The [Display] a value is named by: its own — the parameter's, or the property a default entry is made from — else
    // that of the aggregate's property of its name, which the entry writes (`VehicleId vehicle` → `Vehicle`).
    private static AttributeData? DisplayedBy(EntryValue value, INamedTypeSymbol aggregate) =>
        DisplaySource.DisplayOf(value.Annotated)
        ?? DisplaySource.DisplayOf(PropertyNamed(aggregate, Capitalised(value.Name)));

    // A list of links as the ids each names: a field that holds a list of ids (a multiple select), filled from the links.
    private static FormField IdsFieldOf(EntryValue value, IdList ids) =>
        new(Capitalised(value.Name), "global::System.Collections.Generic.List<" + ids.Element + ">", null, Optional: false, Required: false, Text: false, ids.Fill)
        {
            Values = true,
        };

    // The members the aggregate's static Configure gates — `b.Gated(x => x.Card, Module.Tachograph)` — read as written.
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
        // starts empty and keeps what is stored, the request handing the entry a Change of it.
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

    // A stored value no field holds — a record of several values that derives from no Value, a class — held by the
    // request as it is: no control is drawn for it, but the generated CreateRequest and
    // UpdateRequest still carry it, filled from the aggregate, refused as required when left null and the value may not be.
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
        return new FormField(property, Optionally(declared), null, optional, Required: !optional, Text: false, fill) { Plain = true };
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

    // The aggregate's property of the parameter's name and type, whose value the request says is stored, or null for none.
    private static string? StoredProperty(INamedTypeSymbol aggregate, string parameter, ITypeSymbol type) =>
        PropertyNamed(aggregate, Capitalised(parameter.TrimStart('@'))) is { } held && Same(Bare(held.Type), Bare(type)) ? held.Name : null;

    // What the request holds a parameter as, and hands its entry: a Change of a value it keeps unread, else the parameter's own type.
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
            return new FormField(property, UploadFqn + "?", null, optional, Required: !optional, Text: false, Fill: null) { Attachment = true };
        }

        var held = aggregate.GetMembers(property).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic);
        // A declared default (`int count = 3`) is what the field starts from where nothing is read into it; a null one is empty.
        var field = MemberField(property, parameterType, optional, held, "aggregate", lift: true);
        // What the parameter's own attributes say of its field: `[DataType(DataType.Date)] WallMoment? at` is a day.
        if (field is not null)
        {
            var value = parameterType is INamedTypeSymbol named && OneValueOf(named) is { } inner ? inner : parameterType;
            field = field with { Shape = FieldShapeHints.Annotated(parameter.Annotated, value, field.Shape) };
        }

        return field is { ValueObject: null } && parameter.StartsFrom is { } start ? field with { Default = start } : field;
    }

    // The one value a value object holds: the positional parameter of one declared from Text, Number, Integer, Day,
    // Moment or FileValue (its Upload), or of a one-member `record TankSize(int Value) : Value` — whose value is one a field holds as it is.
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

    // A value a field holds as it is: text, a number, a day, a bool, an enum, an id — any value type, and a string.
    private static bool IsFormValue(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_String || type.IsValueType || type.TypeKind == TypeKind.Error;

    private static string Capitalised(string name) =>
        name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name.Substring(1);

}
