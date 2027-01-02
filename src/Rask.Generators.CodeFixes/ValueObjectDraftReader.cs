using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Reads the value object RASK130's and RASK369's fix declares for a bare property from the rules already written on it:
// the [Required]/[StringLength]/[MaxLength]/[MinLength]/[Range] it carries. Each becomes the base record's argument that
// says the same, and is taken off the property; [Required] makes the value object required — the property no longer
// holds `?`.
//
// Null — no fix — whenever the rewrite would not mean what was written: a type no base record holds, a name already
// taken, two rules that disagree, a DataAnnotations rule no base argument carries (left behind, it would say nothing
// any more), or an attribute written in another file.
internal static class ValueObjectDraftReader
{
    private const string ValuesNamespace = "Rask.Values";
    private const string DataAnnotations = "System.ComponentModel.DataAnnotations.";

    public static ValueObjectDraft? Read(SemanticModel model, PropertyDeclarationSyntax node, CancellationToken cancellationToken)
    {
        if (model.GetDeclaredSymbol(node, cancellationToken) is not IPropertySymbol { ContainingType: { } owner } property ||
            ValueBase.Of(Held(property.Type, out var nullable)) is not { } valueBase ||
            model.Compilation.GetTypeByMetadataName(ValuesNamespace + "." + valueBase.Name) is null)
        {
            return null;
        }

        var name = owner.Name + property.Name;
        if (model.LookupNamespacesAndTypes(node.SpanStart, name: name).Any())
        {
            return null;
        }

        var arguments = new BaseArguments();
        var attributes = ReadAttributes(property, node.SyntaxTree, valueBase, arguments, cancellationToken);
        if (attributes is null || arguments.Conflicts)
        {
            return null;
        }

        // A [Required] says the value must be given: the value object is held as it is, its type then requiring it.
        nullable &= !arguments.Required;

        if (valueBase.IsText && !nullable && !arguments.Required && !(arguments.Number("MinLength") >= 1))
        {
            arguments.Set("Required", "false");
        }

        var (baseName, needsUsing) = BaseName(model, node.SpanStart, valueBase.Name);
        var held = Held(property.Type, out _).ToMinimalDisplayString(model, node.SpanStart);
        var declaration = "public sealed partial record " + name + "(" + held + " Value) : " + baseName + "(Value" +
                          string.Concat(valueBase.Parameters.Where(arguments.Has).Select(p => ", " + p + ": " + arguments[p])) + ");";

        return new ValueObjectDraft(name, declaration, nullable, needsUsing, attributes);
    }

    // The value a property holds — `int` for `int?` — and whether it may be left empty.
    private static ITypeSymbol Held(ITypeSymbol type, out bool nullable)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } optional)
        {
            nullable = true;
            return optional.TypeArguments[0];
        }

        nullable = type.NullableAnnotation == NullableAnnotation.Annotated;
        return type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
    }

    // `Text`, where it binds to Rask's; `Rask.Values.Text` where another Text is in scope; `Text` and a using where none is.
    private static (string Name, bool NeedsUsing) BaseName(SemanticModel model, int position, string name)
    {
        if (UsingDirectives.Binds(model, position, name, ValuesNamespace + "." + name))
        {
            return (name, false);
        }

        return model.LookupNamespacesAndTypes(position, name: name).Any()
            ? (ValuesNamespace + "." + name, false)
            : (name, true);
    }

    // The attributes the base record's arguments take over; null when a validation attribute stays that no base
    // argument carries — on a value object it would refuse every value.
    private static List<AttributeSyntax>? ReadAttributes(
        IPropertySymbol property, SyntaxTree tree, ValueBase valueBase, BaseArguments arguments, CancellationToken cancellationToken)
    {
        var redundant = new List<AttributeSyntax>();
        foreach (var attribute in property.GetAttributes())
        {
            var name = attribute.AttributeClass?.ToDisplayString() ?? "";
            if (!name.StartsWith(DataAnnotations, StringComparison.Ordinal) || !IsValidation(attribute.AttributeClass))
            {
                continue;
            }

            var required = string.Equals(name, DataAnnotations + "RequiredAttribute", StringComparison.Ordinal);
            if (attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken) is not AttributeSyntax syntax ||
                syntax.SyntaxTree != tree ||
                (required ? attribute.NamedArguments.Length > 0 : !AttributeArguments.Read(attribute, name.Substring(DataAnnotations.Length), valueBase, arguments)))
            {
                return null;
            }

            arguments.Required |= required;

            redundant.Add(syntax);
        }

        return redundant;
    }

    // Whether the attribute validates: a ValidationAttribute, or a [DataType], which RASK369 reports as well.
    internal static bool IsValidation(INamedTypeSymbol? attribute)
    {
        for (var current = attribute; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() is DataAnnotations + "ValidationAttribute" or DataAnnotations + "DataTypeAttribute")
            {
                return true;
            }
        }

        return false;
    }
}
