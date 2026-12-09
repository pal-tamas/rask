using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What an entity's members and class say of the model through Rask's attributes —
///     <see cref="DefaultAttribute" />, <see cref="InUseAttribute" />, <see cref="MissingAttribute" /> — written as the
///     entity's own <c>Configure</c> would write it, so the model, the snapshot and every migration are the same either way.
/// </summary>
/// <remarks>
///     Applied after Rask's conventions have mapped every column — a <c>BelongsTo</c>'s key, the tenant's — and before the
///     app's <c>Model</c> and each entity's <c>Configure</c>, which can still say otherwise.
/// </remarks>
internal static class DeclaredAttributes
{
    /// <summary>Applies the attributes of every entity in <paramref name="entityTypes" />.</summary>
    internal static void Apply(List<IMutableEntityType> entityTypes)
    {
#pragma warning disable S3267 // ClrType's trimmer annotation survives a local, not a Select projection
        foreach (var entityType in entityTypes)
        {
            var clrType = entityType.ClrType;
            if (entityType.IsOwned() || !typeof(IEntity).IsAssignableFrom(clrType))
            {
                continue;
            }

            ApplyClass(entityType, clrType);
            foreach (var member in Members(clrType))
            {
                // A member of a mapped base is the base's to say, once for the whole hierarchy.
                if (entityType.BaseType is { } mapped && member.DeclaringType is { } declaring && declaring.IsAssignableFrom(mapped.ClrType))
                {
                    continue;
                }

                ApplyMember(entityType, member);
            }
        }
#pragma warning restore S3267
    }

    private static void ApplyClass(IMutableEntityType entityType, Type clrType)
    {
        // Declared on this class, not inherited from a base mapped in the same hierarchy: the base's own entity says it.
        if (clrType.GetCustomAttribute<InUseAttribute>(inherit: false)?.Message is { Length: > 0 } inUse)
        {
            entityType.SetAnnotation(ReferencedDelete.EntityAnnotation, inUse);
        }

        if (clrType.GetCustomAttribute<MissingAttribute>(inherit: false)?.Message is { Length: > 0 } missing)
        {
            entityType.SetAnnotation(ReferencedTenantCheck.EntityAnnotation, missing);
        }
    }

    private static void ApplyMember(IMutableEntityType entityType, PropertyInfo member)
    {
        var reference = BelongsToKeys.Find(entityType.ClrType, member.Name);
        var column = entityType.FindProperty(reference?.KeyName ?? member.Name);

        if (member.GetCustomAttribute<DefaultAttribute>(inherit: true) is { } declared)
        {
            Default(entityType, member, column, declared);
        }

        if (member.GetCustomAttribute<MissingAttribute>(inherit: true) is { } missing)
        {
            Missing(entityType, member, column, reference, missing);
        }
    }

    // b.Default(x => x.Limit, Limit.Create(10000)): the constant made the member's type first.
    private static void Default(IMutableEntityType entityType, PropertyInfo member, IMutableProperty? column, DefaultAttribute declared)
    {
        if (column is null)
        {
            throw Unmapped(entityType, member, "[Default]", "a value object of several columns states each column's default in Configure");
        }

        column.ValueGenerated = ValueGenerated.Never;
        column.SetAnnotation(DatabaseDefaultConvention.Annotation, new DeclaredDefault(DefaultKind.Value, Converted(entityType, member, declared.Value)));
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A value object's static Create, which its own entries call; one the trimmer took fails the model's build with its name.")]
    private static object? Converted(IMutableEntityType entityType, PropertyInfo member, object constant)
    {
        var type = Nullable.GetUnderlyingType(member.PropertyType) ?? member.PropertyType;
        if (type.IsInstanceOfType(constant))
        {
            return constant;
        }

        if (type.IsEnum)
        {
            return Enum.ToObject(type, constant);
        }

        if (constant is IConvertible && typeof(IConvertible).IsAssignableFrom(type))
        {
            return Convert.ChangeType(constant, type, CultureInfo.InvariantCulture);
        }

        var create = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                         .FirstOrDefault(m => string.Equals(m.Name, "Create", StringComparison.Ordinal) && m.ReturnType == type &&
                                              m.GetParameters() is [var first, .. var rest] && rest.All(static p => p.HasDefaultValue) &&
                                              (first.ParameterType.IsInstanceOfType(constant) || typeof(IConvertible).IsAssignableFrom(first.ParameterType)))
                     ?? throw new InvalidOperationException(
                         $"[Default({constant})] on {entityType.ClrType.Name}.{member.Name}: {type.Name} has no static Create taking one value. " +
                         $"Give the default in Configure: b.Default(x => x.{member.Name}, …).");

        var parameters = create.GetParameters();
        var given = parameters[0].ParameterType.IsInstanceOfType(constant)
            ? constant
            : Convert.ChangeType(constant, Nullable.GetUnderlyingType(parameters[0].ParameterType) ?? parameters[0].ParameterType, CultureInfo.InvariantCulture);
        object?[] arguments = [given, .. parameters.Skip(1).Select(static p => p.DefaultValue)];
        try
        {
            return create.Invoke(null, arguments);
        }
        catch (TargetInvocationException refused) when (refused.InnerException is not null)
        {
            throw new InvalidOperationException(
                $"[Default({constant})] on {entityType.ClrType.Name}.{member.Name}: {type.Name}.Create refused it — {refused.InnerException.Message} " +
                $"A default the value object refuses is written as the column stores it: b.StoredDefault(x => x.{member.Name}, {constant}).",
                refused.InnerException);
        }
    }

    // b.Reference(x => x.Vehicle).WhenMissing("…"), or the column's own key for a hand-written id.
    private static void Missing(
        IMutableEntityType entityType, PropertyInfo member, IMutableProperty? column, BelongsToDeclaration? reference, MissingAttribute missing)
    {
        var key = column is null ? null : entityType.FindForeignKeys(column).FirstOrDefault();
        if (key is null)
        {
            throw Unmapped(entityType, member, "[Missing]", reference is null
                ? "it goes on a BelongsTo, or on the class every reference to it says it for"
                : "the reference maps no relationship");
        }

        key.SetAnnotation(ReferencedTenantCheck.RelationshipAnnotation, missing.Message);
    }

    private static InvalidOperationException Unmapped(IMutableEntityType entityType, PropertyInfo member, string attribute, string why) =>
        new($"{attribute} on {entityType.ClrType.Name}.{member.Name}: the member maps no column of its own — {why}.");

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "A mapped entity's public properties, which EF Core roots.")]
    private static IEnumerable<PropertyInfo> Members(Type clrType) =>
        clrType.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(static p => p.IsDefined(typeof(DefaultAttribute), inherit: true) || p.IsDefined(typeof(MissingAttribute), inherit: true));
}
