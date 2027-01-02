namespace Rask;

/// <summary>Several answers as a member holds them.</summary>
internal static class Answers
{
    /// <summary>A collection of <paramref name="declared" /> holding <paramref name="picked" />: an array, a set, or a list, which every interface of the rest takes.</summary>
    internal static object Of<T>(Type declared, IReadOnlyList<object?> picked)
    {
        IEnumerable<T> answers = picked.Cast<T>();
        if (declared == typeof(T[]))
        {
            return answers.ToArray();
        }

        return declared == typeof(HashSet<T>) || declared == typeof(ISet<T>) || declared == typeof(IReadOnlySet<T>) ? answers.ToHashSet() : answers.ToList();
    }

    /// <summary>The same where the answers' own type is known by the member alone: an array of any, or a list of text.</summary>
    internal static object Of(Type declared, IReadOnlyList<object?> picked)
    {
        if (declared == typeof(List<string>) || declared == typeof(IReadOnlyList<string>) || declared == typeof(ICollection<string>))
        {
            return picked.Cast<string>().ToList();
        }

        if (!declared.IsArray)
        {
            throw new InvalidOperationException($"Several answers are held in an array, or a list of text; not in a {declared.Name}.");
        }

        var answers = Array.CreateInstanceFromArrayType(declared, picked.Count);
        for (var i = 0; i < picked.Count; i++)
        {
            answers.SetValue(picked[i], i);
        }

        return answers;
    }

    /// <summary>What <paramref name="held" /> holds, one by one: a member of one answer has one or none.</summary>
    internal static IReadOnlyList<object?> In(object? held, bool several) => (held, several) switch
    {
        (null, _) => [],
        (System.Collections.IEnumerable all, true) => [.. all.Cast<object?>()],
        _ => [held],
    };

    /// <summary>Whether a member of <paramref name="type" /> holds several answers.</summary>
    internal static bool Several(Type type) => type != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(type);

    /// <summary>The type of one answer: what a collection holds, or the member's own, without its "or nothing".</summary>
    internal static Type One(Type member)
    {
        var one = Several(member) switch
        {
            true when member.IsArray => member.GetElementType()!,
            true when member.IsGenericType => member.GetGenericArguments()[0],
            _ => member,
        };
        return Nullable.GetUnderlyingType(one) ?? one;
    }

    /// <summary>Whether choosing nothing is an answer: the member can hold none, and no rule asks for one.</summary>
    internal static bool MayBeNone(Type type, LambdaExpression? bound) =>
        (!type.IsValueType || Nullable.GetUnderlyingType(type) is not null) && (bound is null || (TakesNull(bound, type) && !RaskValidation.IsRequired(bound)));

    // A `string` is not a `string?`, though both are one type at run time: a member declared to hold text is never emptied to null.
    private static bool TakesNull(LambdaExpression bound, Type type)
    {
        var body = bound.Body is UnaryExpression { NodeType: ExpressionType.Convert } cast ? cast.Operand : bound.Body;
        return body is not MemberExpression { Member: System.Reflection.PropertyInfo member } || BoundFieldHandlers.IsNullableProperty(member, Nullable.GetUnderlyingType(type), type);
    }

    /// <summary>Whether a pick is what the member holds already: nothing is written then, and nobody is told. Under a message it is an answer all the same.</summary>
    internal static bool IsNoChange(ExpressionAccessor.Accessor? accessor, EditContext? form, object? held, object? picked, bool several) =>
        accessor is not null && form?.IsInvalid(accessor.Field) != true && In(held, several).SequenceEqual(In(picked, several));
}
