using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     Stores a <see cref="Secret" /> as the ciphertext of the text it holds, wherever it is held — a column of its own,
///     or a member of a value object inside a JSON column. Registered for each secret type a model holds by generated code.
/// </summary>
/// <typeparam name="T">The secret: <c>record CarrierApiKey(string Value) : Secret</c>.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class SecretConverter<[DynamicallyAccessedMembers(OneTextValue.Built)] T>()
    : ValueConverter<T, string>(secret => Protect(secret), stored => Unprotect(stored))
    where T : Secret
{
    private static readonly Func<string, T> Build = OneTextValue.Maker<T>();

    private static string Protect(T secret) => SecretKeeping.Current.Protect(secret.Reveal());

    // A stored value loads past its rules, as every stored value does.
    private static T Unprotect(string stored)
    {
        var text = SecretKeeping.Current.Unprotect(stored);
        using (RowLoading.Begin())
        {
            return Build(text);
        }
    }
}
