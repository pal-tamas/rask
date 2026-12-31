using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>The same for a number, a date, an enum or a typed id every row has.</summary>
public static class ProjectionValueChoices
{
    /// <inheritdoc cref="ProjectionChoices.Choices{TEntity, TValue}(Projection{TEntity, TValue})" />
    public static IChoiceSource<TValue> Choices<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] TValue>(
        this Projection<TEntity, TValue> values)
        where TEntity : class
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(values);
        return new ValueChoices<TValue>(values, values.List);
    }
}
