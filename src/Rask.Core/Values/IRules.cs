namespace Rask.Values;

/// <summary>
///     The rules of a model that is no aggregate — a body an endpoint takes, an entry's request, a job's payload, a form's
///     or a filter's own model — written as an aggregate writes its <c>Saving()</c>: every problem at once, each under the
///     member it names.
/// </summary>
/// <remarks>
///     <para>
///         Asked wherever the model travels, with nothing registered: by a form over it as a field is committed and on
///         submit, by an entry called with it, by <c>Jobs.Enqueue</c> for a payload, and by a minimal API or a controller
///         action that binds it, which answer <c>422</c> with the problems under <c>errors</c>.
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
