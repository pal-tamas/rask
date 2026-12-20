namespace Rask.Values;

/// <summary>
///     The app's own sentence for a unique value someone else already holds, in place of the one Rask builds from the
///     [Display] names:
///     <code>
///     public sealed partial record VatNumber(string Value) : Text(Value), Unique&lt;Tenant&gt;, UniqueRefused
///     {
///         public static string Refused =&gt; Texts.VatNumberTaken;
///     }
///     </code>
/// </summary>
/// <remarks>
///     <see cref="Refused" /> is read as each refusal is made, so a resource string follows the reader's culture — the value
///     object's counterpart of an EF Core index's <c>.Refused(() =&gt; …)</c>. A sentence that names the row holding the
///     value says <see cref="UniqueRefused{THolder}" /> instead.
/// </remarks>
public interface UniqueRefused
{
    /// <summary>What a save that breaks the value's unique index is refused with, under the field.</summary>
    static abstract string Refused { get; }
}
