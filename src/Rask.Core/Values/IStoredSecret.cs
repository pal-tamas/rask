using System.ComponentModel;

namespace Rask.Values;

/// <summary>
///     How Rask.Data stores a <see cref="Secret" /> or a <see cref="SecretHash" />: implemented by the generated half of
///     each one an app declares; not an API to write against.
/// </summary>
/// <typeparam name="TSelf">The secret's own type.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IStoredSecret<TSelf>
    where TSelf : Value
{
    /// <summary>
    ///     The Data Protection purpose a <see cref="Secret" /> is encrypted under, beside Rask's own: the type's name,
    ///     unless the record declares <c>public static string Purpose =&gt; "…";</c> itself — the name it had, once it is renamed.
    /// </summary>
    static abstract string Purpose { get; }

    /// <summary>
    ///     The value as a row holds it, made without asking its rules: a <see cref="Secret" />'s text once it is decrypted,
    ///     a <see cref="SecretHash" />'s hash text.
    /// </summary>
    /// <param name="stored">What was stored.</param>
    /// <returns>The value.</returns>
    static abstract TSelf FromStore(string stored);
}
