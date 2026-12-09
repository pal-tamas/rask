using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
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
///         A <see cref="Code" /> is an id: its column is named as a <c>BelongsTo</c> of the same name names its own —
///         <c>Currency</c> is <c>CurrencyId</c> — and indexed as one is, so a reference to a table of these rows becomes a
///         code with no column changed, and the migration only drops the foreign key (and the table, when the app drops it).
///         A <see cref="Code{TValue}" /> of text is as long as its longest value.
///     </para>
///     <para>
///         At convention strength: the app's <c>Configure</c> (<c>HasColumnName</c>, <c>HasMaxLength</c>) has the last word.
///     </para>
/// </remarks>
internal sealed class CodeColumnsConvention : IPropertyAddedConvention
{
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
        propertyBuilder.HasConversion(Converters.GetOrAdd(kind.Type, static (_, of) => new CodeConverter(of), kind));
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

    // The code as its stored value, and back: a value no static declares is read as an unknown one, never refused.
    private sealed class CodeConverter(ICodeKind kind) : ValueConverter(ToStored(kind), FromStored(kind))
    {
        private static readonly MethodInfo Read = typeof(ICodeKind).GetMethod(nameof(ICodeKind.Read))!;

        private static readonly PropertyInfo Stored = typeof(ICode).GetProperty(nameof(ICode.Value))!;

        public override Func<object?, object?> ConvertToProvider { get; } = static code => (code as ICode)?.Value;

        public override Func<object?, object?> ConvertFromProvider { get; } = stored => stored is null ? null : kind.Read(stored);

        public override Type ModelClrType => kind.Type;

        public override Type ProviderClrType => kind.Stored;

        // code => (TValue)((ICode)code).Value
        private static LambdaExpression ToStored(ICodeKind kind)
        {
            var code = Expression.Parameter(kind.Type, "code");
            return Expression.Lambda(Expression.Convert(Expression.Property(Expression.Convert(code, typeof(ICode)), Stored), kind.Stored), code);
        }

        // stored => (TCode)kind.Read((object)stored)
        private static LambdaExpression FromStored(ICodeKind kind)
        {
            var stored = Expression.Parameter(kind.Stored, "stored");
            return Expression.Lambda(
                Expression.Convert(Expression.Call(Expression.Constant(kind, typeof(ICodeKind)), Read, Expression.Convert(stored, typeof(object))), kind.Type),
                stored);
        }
    }
}
