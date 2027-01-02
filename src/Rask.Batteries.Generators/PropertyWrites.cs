using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Writes into an entity's properties from generated code, with no <c>partial</c> and no reflection: a private setter,
///     or the backing field of a <c>{ get; }</c> property, reached through an <c>[UnsafeAccessor]</c>.
/// </summary>
internal static class PropertyWrites
{
    private const string UnsafeAccessor = "global::System.Runtime.CompilerServices.UnsafeAccessor";
    private const string UnsafeAccessorKind = "global::System.Runtime.CompilerServices.UnsafeAccessorKind";

    private static readonly SymbolDisplayFormat TypeFormat = GeneratedModelShape.TypeFormat;

    /// <summary>How <paramref name="property" /> is written, through an accessor named <paramref name="accessorName" />.</summary>
    public static Write WriteOf(IPropertySymbol property, ModelWriteKind kind, string accessorName, bool byRef)
    {
        var declaring = property.ContainingType;

        // A generic declaring type is matched against its open signature (set_Id(!0), not set_Id(Guid)), so
        // the accessor has to be declared in a generic context carrying the same type parameters — and their
        // constraints, or naming `Entity<TId>` inside it is CS0453 / CS8714 for a base that constrains TId.
        if (declaring.IsGenericType)
        {
            var definition = declaring.OriginalDefinition;
            return new Write(
                kind,
                accessorName,
                definition.ToDisplayString(TypeFormat),
                property.OriginalDefinition.Type.ToDisplayString(TypeFormat),
                string.Join(", ", definition.TypeParameters.Select(static t => t.Name)),
                string.Join(", ", declaring.TypeArguments.Select(static t => t.ToDisplayString(TypeFormat))),
                TypeConstraints.Clauses(definition.TypeParameters),
                byRef);
        }

        return new Write(
            kind,
            accessorName,
            declaring.ToDisplayString(TypeFormat),
            property.Type.ToDisplayString(TypeFormat),
            null,
            null,
            "",
            byRef);
    }

    /// <summary>The <c>[UnsafeAccessor]</c> declaration <paramref name="write" /> calls, at class level.</summary>
    public static void EmitAccessor(StringBuilder s, Write write, string memberName)
    {
        s.AppendLine();
        var attribute = write.Kind == ModelWriteKind.Setter
            ? "[" + UnsafeAccessor + "(" + UnsafeAccessorKind + ".Method, Name = \"set_" + memberName + "\")]"
            : "[" + UnsafeAccessor + "(" + UnsafeAccessorKind + ".Field, Name = \"<" + memberName + ">k__BackingField\")]";

        // A value type is reached by reference, or the accessor would write into a copy.
        var target = (write.ByRef ? "ref " : "") + write.TargetType;
        var signature = write.Kind == ModelWriteKind.Setter
            ? "void {0}(" + target + " target, " + write.ValueType + " value);"
            : "ref " + write.ValueType + " {0}(" + target + " target);";

        if (write.TypeParameters is null)
        {
            s.Append("    ").AppendLine(attribute);
            s.Append("    private static extern ").AppendLine(string.Format(CultureInfo.InvariantCulture, signature, write.AccessorName));
        }
        else
        {
            s.Append("    private static class ").Append(write.AccessorName).Append('<').Append(write.TypeParameters).Append('>')
                .AppendLine(write.Constraints);
            s.AppendLine("    {");
            s.Append("        ").AppendLine(attribute);
            s.Append("        public static extern ").AppendLine(string.Format(CultureInfo.InvariantCulture, signature, "Invoke"));
            s.AppendLine("    }");
        }
    }

    /// <summary>The statement that writes <paramref name="value" /> into <paramref name="receiver" />'s property.</summary>
    public static string Assignment(Write write, string receiver, string name, string value)
    {
        var target = (write.ByRef ? "ref " : "") + receiver;
        return write.Kind switch
        {
            ModelWriteKind.Public => receiver + "." + name + " = " + value + ";",
            ModelWriteKind.Setter when write.TypeParameters is null => write.AccessorName + "(" + target + ", " + value + ");",
            ModelWriteKind.Setter => write.AccessorName + "<" + write.TypeArguments + ">.Invoke(" + target + ", " + value + ");",
            _ when write.TypeParameters is null => write.AccessorName + "(" + target + ") = " + value + ";",
            _ => write.AccessorName + "<" + write.TypeArguments + ">.Invoke(" + target + ") = " + value + ";",
        };
    }

    /// <summary>Who can produce the key of a row inserted WITHOUT one, and the C# that does when it is this code.</summary>
    /// <remarks>
    ///     <list type="bullet">
    ///         <item>A Guid: this code, as Rask.Uuid.Create() (version 7, time-ordered and strictly increasing, so the
    ///         primary-key index stays append-only), and the same inside a strongly-typed id over a Guid.</item>
    ///         <item>An integer: the store's identity column. Rask.Data's key convention leaves integer keys store-generated
    ///         and marks every other Entity&lt;TId&gt; key never-generated, so EF produces nothing else — unless the
    ///         aggregate's own Configure says the key is never generated, and then it is the caller's like any other. A
    ///         strongly-typed id over an int or a long is the store's identity too, the same way.</item>
    ///         <item>Anything else — a string, a strongly-typed id over a string — has no value the row could be keyed by
    ///         that the caller did not choose: the caller's.</item>
    ///     </list>
    /// </remarks>
    public static (KeySource Source, string? Factory) KeySourceOf(ITypeSymbol? idType, bool neverGenerated)
    {
        if (idType is null)
        {
            return (KeySource.None, null);
        }

        if (KeyConfiguration.IsInteger(idType))
        {
            return (neverGenerated ? KeySource.Caller : KeySource.Store, null);
        }

        if (idType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) is "global::System.Guid")
        {
            return (KeySource.Guid, "global::Rask.Uuid.Create()");
        }

        return ModelRegistryGenerator.StronglyTypedId.For(idType) switch
        {
            { Problem: null, TypeName: { } typeName, ValueTypeName: "global::System.Guid" } =>
                (KeySource.Guid, TypedIdCreate.Has(idType)
                    ? typeName + ".Create()"
                    : "new " + typeName + "(global::Rask.Uuid.Create())"),
            _ => (KeySource.Caller, null),
        };
    }
}
