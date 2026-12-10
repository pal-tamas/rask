namespace Rask.Values;

/// <summary>
///     The rules of a model that is no aggregate — a request an endpoint or a command takes, a form's or a filter's own
///     model — written as an aggregate writes its <c>Rules()</c>: every problem at once, each under the member it names.
/// </summary>
/// <remarks>
///     <para>
///         Asked wherever the model travels, with nothing registered: by a <c>Form.Model(model)</c> as a field is committed
///         and on submit, by a dispatched command before its handler runs (and before an <c>[OffThread]</c> one leaves the
///         browser), and by a minimal API or a controller action that binds it, which answer <c>422</c> with the problems
///         under <c>errors</c>.
///     </para>
///     <para>
///         A single value's rule — a length, a range, a pattern — belongs to its value object, which refuses a bad value
///         as it is read; write here what is about several members together, or what has to ask the store.
///     </para>
///     <code>
///     public sealed class Shipment : IRules
///     {
///         public DateOnly Pickup { get; set; }
///         public DateOnly Delivery { get; set; }
///
///         public async IAsyncEnumerable&lt;Problem&gt; Rules()
///         {
///             if (Delivery &lt;= Pickup) yield return Problem.At(Delivery, "Delivery is after pickup.");
///         }
///     }
///     </code>
/// </remarks>
public interface IRules
{
    /// <summary>
    ///     What is wrong with the model: one <see cref="Problem" /> per broken rule, under the member it is about
    ///     (<c>Problem.At(Delivery, "…")</c>), or <c>Problem.Whole("…")</c> for the model as a whole. Nothing when it may
    ///     be taken.
    /// </summary>
    /// <returns>Every problem, at once.</returns>
    /// <remarks>
    ///     An async sequence, as an aggregate's: a body with no <c>await</c> needs none, and one that asks the store passes
    ///     <c>Current.Cancellation</c>.
    /// </remarks>
    IAsyncEnumerable<Problem> Rules();
}
