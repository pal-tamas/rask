using System.ComponentModel;

namespace Rask.Values;

/// <summary>
///     The purpose a stored secret is kept under, whatever its type: the half of <see cref="IStoredSecret{TSelf}" /> that
///     does not name the type, so it is one member and not one per secret type. Implemented by generated code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IStoredSecret
{
    /// <summary>
    ///     The Data Protection purpose a <see cref="Secret" /> is encrypted under, beside Rask's own: the type's name,
    ///     unless the record declares <c>public static string Purpose =&gt; "…";</c> itself — the name it had, once it is renamed.
    /// </summary>
    static abstract string Purpose { get; }
}
