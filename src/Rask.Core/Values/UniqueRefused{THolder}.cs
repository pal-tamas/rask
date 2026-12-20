namespace Rask.Values;

/// <summary>
///     The app's own sentence for a unique value someone else already holds, naming the row that holds it — read off its
///     read face:
///     <code>
///     public sealed partial record VatNumber(string Value) : Text(Value), Unique&lt;Tenant&gt;, UniqueRefused&lt;CompanyRead&gt;
///     {
///         public static string Refused(CompanyRead holder) =&gt; Texts.VatNumberTakenBy(holder.Name);
///     }
///     </code>
/// </summary>
/// <remarks>
///     <para>
///         The holder is read as each refusal is made, through the refusing save's connection and transaction (one of its
///         own where the database ended the transaction, as SQL Server under <c>XACT_ABORT ON</c> does), among the
///         refused row's own tenant's rows only: a value unique across every tenant never names another tenant's row.
///         <see cref="Refused" /> runs then too, so a resource string follows the reader's culture.
///     </para>
///     <para>
///         Where no stored row can be read — two rows of one save holding the value, another tenant's row, a row a
///         concurrent save has not committed yet — the refusal says the catalog's sentence of the [Display] names instead.
///         The value is held only by the entity whose read face <typeparamref name="THolder" /> is (RASK327).
///     </para>
/// </remarks>
/// <typeparam name="THolder">The read face of the entity holding the value: <c>CompanyRead</c> beside <c>Company</c>.</typeparam>
public interface UniqueRefused<in THolder>
    where THolder : class
{
    /// <summary>What a save that breaks the value's unique index is refused with, under the field.</summary>
    /// <param name="holder">The stored row that already holds the value.</param>
    static abstract string Refused(THolder holder);
}
