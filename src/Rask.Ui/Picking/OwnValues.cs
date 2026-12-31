using Rask.Values;

namespace Rask;

/// <summary>What a list offers when the page hands it no rows: the values its member's type has of its own, an enum's or a code's.</summary>
internal static class OwnValues
{
    /// <summary>The values, by their names; none for a type that has none. A retired value of a code is offered to a member that still holds it.</summary>
    internal static IReadOnlyList<FieldOption> Of(LambdaExpression? bind, Type member, IEnumerable<object?> held)
    {
        var type = Answers.One(member);
        if (CodeKinds.Of(type) is { } kind)
        {
            var holding = held.OfType<ICode>().ToArray();
            return [.. kind.Every.Where(code => !code.IsRetired || holding.Contains(code)).Union(holding.Where(static code => !code.IsKnown)).Select(static code => new FieldOption(code, code.Name))];
        }

        return (bind is null ? null : RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))?.Options) ?? EnumOptions.Of(type);
    }
}
