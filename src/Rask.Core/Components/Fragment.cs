namespace Rask.Core.Components;

// The constructors serve the framework's own `new Fragment(children)`: a collection expression, an error boundary, a message.
/// <summary>
///     Several children under one key, with no element around them: the two parts of an entry in a <c>dl</c>, two rows of a table that go together.
/// </summary>
/// <remarks>
///     <code>
///     Dl[terms.Select(t => Fragment.Key(t.Id)[Dt[t.Name], Dd[t.Meaning]])]
///     </code>
///     <para>The pair moves, comes and goes as one. Children that need no key need no <c>Fragment</c>: <c>[a, b]</c> is enough.</para>
/// </remarks>
public sealed partial class Fragment : Component
{
    /// <summary>A fragment with no children yet.</summary>
    public Fragment() => Children = [];

    internal Fragment(IEnumerable<Component?>? children) => Children = children ?? [];

    internal Fragment(params Component?[] children) : this((IEnumerable<Component?>)children)
    {
    }
}
