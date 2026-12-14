using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rask.Data;

// How a value object of one text — a secret, a password — is made again from the text the column gives back: through
// its constructor taking that text, which EF Core binds the same way.
internal static class OneTextValue
{
    // What making the value back reads: its constructor taking the text.
    internal const DynamicallyAccessedMemberTypes Built =
        DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors;

    internal static Func<string, T> Maker<[DynamicallyAccessedMembers(Built)] T>()
    {
#pragma warning disable S3011 // a value object's constructor may be private by design (RASK127); EF Core binds it the same way
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
#pragma warning restore S3011

        if (typeof(T).GetConstructor(Any, [typeof(string)]) is not { } constructor)
        {
            throw new InvalidOperationException(
                $"'{typeof(T).Name}' is stored as the one text it holds, so it is declared with one: record {typeof(T).Name}(string Value) : ….");
        }

        return text => (T)constructor.Invoke([text]);
    }
}
