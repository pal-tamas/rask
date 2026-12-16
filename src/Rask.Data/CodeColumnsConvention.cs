using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     The column of a code declared in code (<see cref="Code" />, <see cref="Code{TValue}" />): its stored value, read
///     back as the declared value — or, for a value the code no longer declares, one that is not <see cref="ICode.IsKnown" />,
///     so no read fails on it.
/// </summary>
/// <remarks>
///     <para>
///         A <see cref="Code" /> is an id: its column is named as a <c>References</c> of the same name names its own —
///         <c>FuelType</c> is <c>fuel_type_id</c> — and indexed as one is, so a reference to a table of these rows becomes a
///         code with no column changed, and the migration only drops the foreign key (and the table, when the app drops it).
///         A <see cref="Code{TValue}" /> of text is as long as its longest value.
///     </para>
///     <para>
///         At convention strength: the app's <c>Configure</c> (<c>HasColumnName</c>, <c>HasMaxLength</c>) has the last word.
///     </para>
/// </remarks>
internal sealed class CodeColumnsConvention : IPropertyAddedConvention
{
    private static readonly MethodInfo Closed =
        ((Func<ICodeKind, ValueConverter<ICode, object>>)Converter<ICode, object>).Method.GetGenericMethodDefinition();

    // One converter per code, shared by every column of it.
    private static readonly ConcurrentDictionary<Type, ValueConverter> Converters = new();

    /// <summary>Whether any model mapped a code's column: a save asks about retired and unknown values only then.</summary>
    internal static bool Mapped { get; private set; }

    /// <summary>Maps every property of a code as its column, wherever it stands.</summary>
    /// <param name="configurationBuilder">The model's conventions.</param>
    internal static void Add(ModelConfigurationBuilder configurationBuilder)
    {
        // A code is a value, never an entity a reference points at: a property of one is a column.
        configurationBuilder.Properties<ICode>();
        configurationBuilder.Conventions.Add(static _ => new CodeColumnsConvention());
    }

    /// <inheritdoc />
    public void ProcessPropertyAdded(IConventionPropertyBuilder propertyBuilder, IConventionContext<IConventionPropertyBuilder> context)
    {
        var property = propertyBuilder.Metadata;
        if (CodeKinds.Of(property.ClrType) is not { } kind)
        {
            return;
        }

        Mapped = true;
        propertyBuilder.HasConversion(Converters.GetOrAdd(kind.Type, static (_, of) => ConverterOf(of), kind));
        if (kind.LongestText is { } longest)
        {
            propertyBuilder.HasMaxLength(longest);
        }

        if (kind.IsId && property.DeclaringType is IConventionEntityType entity && property.PropertyInfo is not null)
        {
            var column = property.Name + "Id";
            propertyBuilder.HasAnnotation(DeclaredColumn.Annotation, column);
            propertyBuilder.HasColumnName(column);
            entity.Builder.HasIndex([property]);
        }
    }

    // The code as its stored value, and back — a ValueConverter<TCode, TValue> closed over the code's own types, as an
    // app would write it: a value no static declares is read as an unknown one, never refused.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Closed over a mapped code and its stored type, which the model already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "As above: the type arguments are a mapped code and its stored type.")]
    private static ValueConverter ConverterOf(ICodeKind kind) =>
        (ValueConverter)Closed.MakeGenericMethod(kind.Type, kind.Stored).Invoke(null, [kind])!;

    private static ValueConverter<TCode, TValue> Converter<TCode, TValue>(ICodeKind kind)
        where TCode : ICode
        where TValue : notnull =>
        new(code => (TValue)code.Value, stored => (TCode)kind.Read(stored));
}
