using System.ComponentModel;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     Stores a <see cref="Secret" /> as its ciphertext, wherever it is held — a column of its own, or a member of a value
///     object inside a JSON column — encrypted with the host's Data Protection key ring under Rask's purpose and the
///     secret's own. Registered for each secret type a model holds by generated code.
/// </summary>
/// <typeparam name="T">The secret.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class SecretConverter<T>()
    : ValueConverter<T, string>(secret => Protect(secret), stored => Unprotect(stored))
    where T : Secret, IStoredSecret<T>
{
    private static string Protect(T secret) => SecretKeeping.Protector<T>().Protect(secret.Reveal());

    // A stored value loads past its rules, as every stored value does: a rule tightened since does not lose the key.
    private static T Unprotect(string stored) => T.FromStore(SecretKeeping.Protector<T>().Unprotect(stored));
}
