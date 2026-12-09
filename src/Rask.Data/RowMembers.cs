using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rask.Data;

/// <summary>
///     How <c>HasMany.Set(rows)</c> reads a row of <typeparamref name="TRow" /> onto a child of <typeparamref name="TChild" />:
///     its <c>Id</c> as the key, each other member written to the child's member of its name — worked out once per pair.
/// </summary>
/// <typeparam name="TChild">The child.</typeparam>
/// <typeparam name="TRow">The row.</typeparam>
internal static class RowMembers<
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TRow>
    where TChild : class, IEntity
{
    private const string IdName = "Id";

    private static readonly PropertyInfo? IdOfRow = Readable(typeof(TRow)).FirstOrDefault(static p => string.Equals(p.Name, IdName, StringComparison.Ordinal));

    private static readonly (PropertyInfo Row, PropertyInfo Child)[] Written = Pairs(typeof(TRow), typeof(TChild));

    /// <summary>Why a row of this type cannot be set onto the child; <see langword="null" /> when it can.</summary>
    internal static string? Unfit { get; } = UnfitWhy(typeof(TRow), typeof(TChild));

    /// <summary>The child a row stands for: its <c>Id</c>, null for a new one.</summary>
    internal static object? Key(TRow row) => IdOfRow!.GetValue(row);

    /// <summary>Writes each member of <paramref name="row" /> onto the child's member of its name.</summary>
    internal static void Apply(TChild child, TRow row)
    {
        foreach (var (from, to) in Written)
        {
            var value = from.GetValue(row);
            if (value is null && to.PropertyType.IsValueType && Nullable.GetUnderlyingType(to.PropertyType) is null)
            {
                throw new ArgumentException(
                    $"A {typeof(TRow).Name}'s {from.Name} is empty, and {typeof(TChild).Name}.{to.Name} cannot be.", nameof(row));
            }

            to.SetValue(child, value);
        }
    }

    /// <summary>A new child, made through its parameterless constructor, with the row's members set.</summary>
    /// <exception cref="InvalidOperationException">The child has no parameterless constructor.</exception>
    internal static TChild Made(TRow row)
    {
        var child = Construct();
        Apply(child, row);
        return child;
    }

    // EF Core materializes a mapped child through this same constructor, so the trimmer keeps it.
    [UnconditionalSuppressMessage("Trimming", "IL2087",
        Justification = "TChild is a mapped entity type, which EF Core materializes through its parameterless constructor and so roots.")]
    private static TChild Construct()
    {
        try
        {
            return (TChild)Activator.CreateInstance(typeof(TChild), nonPublic: true)!;
        }
        catch (MissingMethodException missing)
        {
            throw new InvalidOperationException(
                $"{typeof(TChild).Name} has no parameterless constructor to make a new child of a row with: make it with " +
                $"Set(rows, row => {typeof(TChild).Name}.For(row, …)).", missing);
        }
    }

    private static IEnumerable<PropertyInfo> Readable(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => p.CanRead && p.GetIndexParameters().Length == 0 && !string.Equals(p.Name, "EqualityContract", StringComparison.Ordinal));

    // Each member of the row beside its Id, with the child's member of its name it is written to — one it cannot be
    // written to is left out here, and UnfitWhy says why.
    private static (PropertyInfo Row, PropertyInfo Child)[] Pairs(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type rowType,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type childType)
    {
        var pairs = new List<(PropertyInfo Row, PropertyInfo Child)>();
        foreach (var member in Readable(rowType).Where(static p => !string.Equals(p.Name, IdName, StringComparison.Ordinal)))
        {
            if (childType.GetProperty(member.Name, BindingFlags.Public | BindingFlags.Instance) is { SetMethod: not null } held &&
                Fits(member.PropertyType, held.PropertyType))
            {
                pairs.Add((member, held));
            }
        }

        return [.. pairs];
    }

    private static string? UnfitWhy(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type rowType,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type childType)
    {
        var row = rowType.Name;
        var child = childType.Name;
        if (IdOfRow is null)
        {
            return $"A {row} names the {child} it stands for by its Id, and {row} has none: give it an Id (null for a new one).";
        }

        foreach (var member in Readable(rowType).Where(static p => !string.Equals(p.Name, IdName, StringComparison.Ordinal)))
        {
            var held = childType.GetProperty(member.Name, BindingFlags.Public | BindingFlags.Instance);
            if (held is null)
            {
                return $"{row}.{member.Name} names nothing of {child}: a row's members are the child's own, named as they are.";
            }

            if (held.SetMethod is null)
            {
                return $"{child}.{member.Name} cannot be written: give it a setter (a private one will do).";
            }

            if (!Fits(member.PropertyType, held.PropertyType))
            {
                return $"{row}.{member.Name} is a {member.PropertyType.Name}, but {child}.{member.Name} is a {held.PropertyType.Name}: " +
                       "a row holds a member as the child does.";
            }
        }

        return null;
    }

    // The child's member takes the row's value as it is — or a row's `T?` for a child's `T`, refused only when empty.
    private static bool Fits(Type row, Type child) =>
        child.IsAssignableFrom(row) || (Nullable.GetUnderlyingType(row) is { } inner && child.IsAssignableFrom(inner));
}
