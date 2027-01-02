using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// What a property's DataAnnotations display attributes tell a control bound to it, or a list that shows it, read at
// compile time so nothing reflects over a generated model or read face — the reading Core makes at run time of a
// hand-written model (AnnotatedShapes): whether it is edited ([Editable(false)]), [DisplayFormat]'s empty text, format and
// null text, the control it names ([UIHint]) and whether a list shows it ([ScaffoldColumn]). Its rules — a length, a
// pattern, the kind of input — are its value object's, never an attribute's.
internal static class FieldShapeHints
{
    private const string Annotations = "System.ComponentModel.DataAnnotations.";
    private const string FieldShapeType = "global::Rask.Core.Forms.FieldShape";
    private const string FieldKindType = "global::Rask.Core.Forms.FieldKind";

    // The attributes a read face carries from the property it reads: how a list names, writes and shows the column.
    private static readonly string[] ShownBy = ["DisplayAttribute", "DisplayFormatAttribute", "ScaffoldColumnAttribute"];

    /// <summary>
    ///     A property's shape: <paramref name="shaped" /> — its value object's or its enum's — told what its
    ///     attributes say; for a property of neither, one of its type's kind only when its attributes say something.
    /// </summary>
    internal static string? Annotated(IPropertySymbol property, string? shaped) => Annotated(property, property.Type, shaped);

    /// <summary>
    ///     The shape of <paramref name="member" /> — a property, or an operation's parameter — holding <paramref name="held" />:
    ///     <paramref name="shaped" /> told what its attributes say, or one of the kind of <paramref name="held" /> when only
    ///     they say something (<c>[Editable(false)] string Note</c>).
    /// </summary>
    internal static string? Annotated(ISymbol member, ITypeSymbol held, string? shaped)
    {
        var init = Read(member.GetAttributes()).Init;
        if (init.Count == 0)
        {
            return shaped;
        }

        var withInit = " { " + string.Join(", ", init) + " }";
        return shaped is null
            ? "new " + FieldShapeType + "(" + FieldKindType + "." + PlainKindOf(held) + ")" + withInit
            : shaped + " with" + withInit;
    }

    /// <summary>
    ///     The <c>[Display]</c>, <c>[DisplayFormat]</c> and <c>[ScaffoldColumn]</c> of <paramref name="property" />, written
    ///     out for the read face's member, so a list's column is named, written and shown as the aggregate's property says.
    /// </summary>
    internal static string ShownAttributes(IPropertySymbol property) =>
        string.Concat(property.GetAttributes()
            .Where(static a => a.AttributeClass is { } type
                               && string.Equals(type.ContainingNamespace?.ToDisplayString() + ".", Annotations, StringComparison.Ordinal)
                               && ShownBy.Contains(type.Name, StringComparer.Ordinal))
            .Select(DisplaySource.Written));

    private static Hints Read(IEnumerable<AttributeData> attributes)
    {
        var hints = new Hints();
        foreach (var attribute in attributes)
        {
            var name = attribute.AttributeClass?.ToDisplayString() ?? "";
            if (name.StartsWith(Annotations, StringComparison.Ordinal))
            {
                hints.Add(name.Substring(Annotations.Length), attribute);
            }
        }

        return hints;
    }

    // What a property of no value object and no enum holds, as Core's AnnotatedShapes.KindOf reads it.
    private static string PlainKindOf(ITypeSymbol type) => KnownKindOf(type) ?? "Text";

    /// <summary>
    ///     The <c>FieldKind</c> a plain value is — <c>Integer</c>, <c>Number</c>, <c>Day</c>, <c>Moment</c>, <c>Text</c>, or
    ///     <c>Choice</c> for a code —
    ///     or null for one of no kind a control is told about (a <c>bool</c>, an enum, an id).
    /// </summary>
    internal static string? KnownKindOf(ITypeSymbol type)
    {
        var held = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

        // A code (Rask.Values.Code, Code<TValue>) is a choice among its values, as Core's AnnotatedShapes.KindOf reads it.
        if (AggregateShape.IsCode(held))
        {
            return "Choice";
        }

        return held.SpecialType switch
        {
            SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16 or
                SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64 => "Integer",
            SpecialType.System_Decimal or SpecialType.System_Double or SpecialType.System_Single => "Number",
            SpecialType.System_DateTime => "Moment",
            SpecialType.System_String => "Text",
            _ => held.ToDisplayString() switch
            {
                "System.DateOnly" => "Day",
                "System.DateTimeOffset" => "Moment",
                _ => null,
            },
        };
    }

    /// <summary>The hints a property's attributes give, gathered attribute by attribute.</summary>
    private sealed class Hints
    {
        private string? _hint;
        private string? _format;
        private string? _nullText;
        private bool _readOnly;
        private bool _keepEmpty;
        private bool _unlisted;

        // The init-only members of a FieldShape, as an object initializer's assignments.
        internal List<string> Init
        {
            get
            {
                var init = new List<string>();
                Assign(init, "ReadOnly", _readOnly ? "true" : null);
                Assign(init, "KeepEmpty", _keepEmpty ? "true" : null);
                Assign(init, "Hint", _hint is { } hint ? Quoted(hint) : null);
                Assign(init, "Format", _format is { } format ? Quoted(format) : null);
                Assign(init, "NullText", _nullText is { } nullText ? Quoted(nullText) : null);
                Assign(init, "Listed", _unlisted ? "false" : null);
                return init;
            }
        }

        internal void Add(string attribute, AttributeData data)
        {
            _hint ??= HintOf(attribute, data);
            _readOnly |= string.Equals(attribute, "EditableAttribute", StringComparison.Ordinal) && Argument(data, 0) is false;
            _unlisted |= string.Equals(attribute, "ScaffoldColumnAttribute", StringComparison.Ordinal) && Argument(data, 0) is false;
            if (string.Equals(attribute, "DisplayFormatAttribute", StringComparison.Ordinal))
            {
                _keepEmpty |= NamedArgument(data, "ConvertEmptyStringToNull") is false;
                _format ??= NamedArgument(data, "DataFormatString") as string is { Length: > 0 } format ? format : null;
                _nullText ??= NamedArgument(data, "NullDisplayText") as string;
            }
        }

        private static object? Argument(AttributeData data, int index) =>
            index < data.ConstructorArguments.Length ? data.ConstructorArguments[index].Value : null;

        private static object? NamedArgument(AttributeData data, string name) =>
            data.NamedArguments.FirstOrDefault(n => string.Equals(n.Key, name, StringComparison.Ordinal)).Value.Value;

        private static string Quoted(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

        private static void Assign(List<string> init, string member, string? value)
        {
            if (value is not null)
            {
                init.Add(member + " = " + value);
            }
        }

        // [UIHint("Switch")]: the name of the control the member asks for.
        private static string? HintOf(string attribute, AttributeData data) =>
            string.Equals(attribute, "UIHintAttribute", StringComparison.Ordinal) && Argument(data, 0) is string { Length: > 0 } hint
                ? hint
                : null;
    }
}
