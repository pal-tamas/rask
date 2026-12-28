using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// What an entry takes and a form holds, one value at a time — read off a parameter the aggregate wrote, a member of the
// spec a list's rows are made into, or synthesized from a property for the default Create and Update an aggregate that
// writes none gets. Every field of a form over an entry is made from one of these, so the two kinds of entry share one
// form.
public sealed partial class OperationGenerator
{
    /// <summary>One value an entry takes, or one member of a row: what its form field is made from.</summary>
    /// <param name="Name">The parameter's name as written (<c>name</c>), or a member's (<c>Quantity</c>).</param>
    /// <param name="Type">What it is: the parameter's or the member's type.</param>
    /// <param name="Optional">Whether it may be null.</param>
    /// <param name="Annotated">What its attributes are read off: the parameter, or the property it was made from.</param>
    /// <param name="Operation">The operation it is given to, which names the form's model (<c>SupplyCreateInput</c>).</param>
    private sealed record EntryValue(string Name, ITypeSymbol Type, bool Optional, ISymbol Annotated, string Operation)
    {
        /// <summary>The C# of the type the entry declares it as: the symbol's, or a generated row list's.</summary>
        public string? DisplayType { get; init; }

        /// <summary>The C# default the entry's parameter declares (<c>default</c> for a null one), or null for none.</summary>
        public string? EntryDefault { get; init; }

        /// <summary>The C# a field nothing fills starts from: a declared default that is not null, or the stored member's initializer; null for none.</summary>
        public string? StartsFrom { get; init; }

        /// <summary>Whether the stored member it is made from starts at a value of its own, so a create may leave it out.</summary>
        public bool Stated { get; init; }

        /// <summary>
        ///     Whether a request that sets nothing leaves it where its initializer put it: the initializer is a value generated
        ///     code cannot say again (<c>Clock.Now</c>), and an unset member is not refused as required.
        /// </summary>
        public bool Unsaid => Stated && StartsFrom is null && (Optional || TakenUnset(Type));

        /// <summary>
        ///     Whether what it is made of may be left out where that is written: a parameter has a default, a member of a spec is
        ///     neither <c>required</c> nor refused as empty. Null for a stored member, whose own start says it.
        /// </summary>
        public bool? Defaulted { get; init; }

        /// <summary>
        ///     Whether a request may not leave it out (RASK382). A parameter's own default says it, nullable or not; a stored member
        ///     is asked what RASK354 asks of a draft: it may not be null and starts at no value.
        /// </summary>
        public bool Needed => Defaulted is { } defaulted ? !defaulted : !Optional && StartsFrom is null && !Unsaid;

        /// <summary>The rows of a list of a generated row type (<c>IEnumerable&lt;SupplyPartRow&gt;</c>), or null.</summary>
        public GeneratedRows? Rows { get; init; }

        /// <summary>The ids of a list of links (<c>IEnumerable&lt;ActivityId&gt;</c>), or null for any other value.</summary>
        public IdList? Ids { get; init; }

        /// <summary>A parameter an operation or a factory declares.</summary>
        public static EntryValue Of(IParameterSymbol parameter) =>
            new EntryValue(parameter.Name, parameter.Type, parameter.NullableAnnotation == NullableAnnotation.Annotated, parameter, parameter.ContainingSymbol.Name)
                .DefaultedAs(parameter);

        /// <summary>A member of the spec a list's rows are made into.</summary>
        public static EntryValue Of(IPropertySymbol member, string operation)
        {
            var optional = member.NullableAnnotation == NullableAnnotation.Annotated || member.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
            return new EntryValue(member.Name, member.Type, optional, member, operation)
            {
                Defaulted = !member.IsRequired && (optional || TakenUnset(member.Type)),
            };
        }

        /// <summary>The same value left out where <paramref name="parameter" /> has a default, and then started at it.</summary>
        public EntryValue DefaultedAs(IParameterSymbol parameter) => this with
        {
            EntryDefault = DefaultOf(parameter),
            StartsFrom = parameter is { HasExplicitDefaultValue: true, ExplicitDefaultValue: not null } ? DefaultOf(parameter) : null,
            Defaulted = parameter.HasExplicitDefaultValue,
        };

        /// <summary>The C# of the type the entry declares it as.</summary>
        public string Declared => DisplayType ?? Type.ToDisplayString(TypeFormat);
    }

    /// <summary>The rows of a generated row type: what each is made from, and how it is built.</summary>
    /// <param name="Spec">The row type: <c>global::Fleet.SupplyPartRow</c>.</param>
    /// <param name="Members">Its members, a field each, the child's <c>Id</c> among them.</param>
    private sealed record GeneratedRows(string Spec, System.Collections.Generic.IReadOnlyList<EntryValue> Members);

    /// <summary>A list of links as the ids of the one other row each names.</summary>
    /// <param name="Element">The C# of the id: <c>global::Fleet.ActivityId</c>.</param>
    /// <param name="Fill">The C# that reads the ids the aggregate holds, off <c>aggregate</c>.</param>
    private sealed record IdList(string Element, string Fill);

    // Whether a member that may not be null is taken, rather than refused as required, while nothing has set it: a text, a
    // bool, a value object of a text that may be empty.
    private static bool TakenUnset(ITypeSymbol type) =>
        type.SpecialType is SpecialType.System_String or SpecialType.System_Boolean ||
        (type is INamedTypeSymbol named && OneValueOf(named) is { SpecialType: SpecialType.System_String } && AggregateShape.AllowsEmptyText(named));

    // The C# a request starts a number, a day or an id at whose parameter says `= default`: its type's default, as the entry
    // called without it is given; null for any other field.
    private static string? BlankOf(FormField field, EntryValue value) =>
        field.Lifted && value is { Defaulted: true, Optional: false, StartsFrom: null, EntryDefault: not null }
            ? "default(" + field.PropertyType.Substring(0, field.PropertyType.Length - 1) + ")"
            : field.RequestDefault;

    // What a member's attributes are read off as: the symbol's own type.
    private static ITypeSymbol TypeOf(ISymbol annotated) => annotated switch
    {
        IPropertySymbol property => property.Type,
        IParameterSymbol parameter => parameter.Type,
        _ => throw new System.ArgumentException("A member or a parameter is read for its attributes.", nameof(annotated)),
    };
}
