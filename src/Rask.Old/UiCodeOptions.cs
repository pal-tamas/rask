using Rask.Values;

namespace Rask.Old;

// What a picker of a code (Rask.Values.Code, Code<TValue>) offers when the page writes no options: the code's values in
// the order it lists them, the retired ones left out — save the one a field already holds, which is shown as held, as
// is a value the code no longer declares.
internal static class UiCodeOptions
{
    /// <summary>The values to offer for <paramref name="type" />, or null when it is no code.</summary>
    /// <param name="type">The bound type, or a nullable one.</param>
    /// <param name="held">What the field holds now.</param>
    /// <returns>The values, or null.</returns>
    internal static List<ICode>? Of(Type type, IEnumerable<object?> held)
    {
        if (CodeKinds.Of(Nullable.GetUnderlyingType(type) ?? type) is not { } kind)
        {
            return null;
        }

        var holding = held.OfType<ICode>().ToList();
        var offered = kind.Every.Where(code => !code.IsRetired || holding.Contains(code)).ToList();
        offered.AddRange(holding.Where(code => !code.IsKnown && !offered.Contains(code)));
        return offered;
    }
}
