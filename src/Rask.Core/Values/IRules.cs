namespace Rask.Values;

/// <summary>
///     A rule is written once, on the type it is about, and is asked in the form, at an endpoint, by a job and at the save. This one is
///     for a model that is no aggregate: a filter, a sign-up, the body of a request.
/// </summary>
/// <remarks>
///     <para><b>Which one do I write?</b></para>
///     <list type="table">
///         <listheader><term>The rule is about</term><description>Write</description></listheader>
///         <item><term>one value: a length, a range, an address</term><description>a <see href="https://rask.sh/docs/guides/value-objects/">value object</see></description></item>
///         <item><term>a value that must be given</term><description>nothing: a type without <c>?</c> is required</description></item>
///         <item><term>several values of one model</term><description><c>IRules</c> on it</description></item>
///         <item><term>an aggregate, at any save</term><description><c>Saving()</c> and its like: <see cref="Problem" /></description></item>
///         <item><term>no two alike</term><description><c>Unique</c> on the value object; the database keeps it</description></item>
///         <item><term>this one form</term><description><c>.Validate(…)</c> on the control or on the <see href="https://rask.sh/docs/guides/forms/#rules">form</see></description></item>
///     </list>
///     <para><b>Where it is asked</b></para>
///     <para>
///         In a form as its fields are left and again at the submit, with the message under the field. At a controller, and at a minimal
///         API mapped in <c>app.MapEndpoints</c>, before your code runs. By <c>Jobs.Enqueue</c>, for the job it is handed. A rule may
///         read the database.
///     </para>
///     <para><b>A rejected request</b></para>
///     <para>An endpoint answers a body that breaks a rule, or holds a value that is none, with a 422 problem document, before your code runs:</para>
///     <code lang="json">
/// {
///   "type": "https://rask.sh/docs/guides/validation/#a-rejected-request",
///   "title": "Validation failed",
///   "status": 422,
///   "errors": { "Delivery": ["Delivery is after pickup."] }
/// }
///     </code>
///     <para>
///         A client asks <c>type</c> whether it was refused by a rule; it stays the same. What is about the request as a whole stands
///         under the empty name.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A <c>[Required]</c> or a <c>[MaxLength]</c> on a property. Rask reads no validation attributes: the type says it.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record Pieces(int Value) : Integer(Value, Min: 1, Max: 100);
///
/// public sealed class Shipment : IRules
/// {
///     public DateOnly Pickup { get; set; }
///     public DateOnly Delivery { get; set; }
///     public Pieces? Quantity { get; set; }
///
///     public async IAsyncEnumerable<Problem> Rules()
///     {
///         if (Delivery <= Pickup)
///         {
///             yield return Problem.At(Delivery, "Delivery is after pickup.");
///         }
///     }
/// }
///
/// public sealed partial class ShipmentPage : Component
/// {
///     private readonly Shipment _shipment = new();
///
///     protected override Component? Render() =>
///         Form.Model(_shipment).OnSubmit(s => Send(s))[
///             Input.Bind(() => _shipment.Pickup),
///             Input.Bind(() => _shipment.Delivery),
///             Validation.Message.Template(errors => P[errors[0]]).For(() => _shipment.Delivery),
///             Button.Type(ButtonType.Submit)["Send"]
///         ];
///
///     private static void Send(Shipment shipment) => Console.WriteLine(shipment.Quantity);
/// }
///     ]]></code>
/// </example>
/// <page address="validation" title="Validation" group="Frontend" order="11" steps="none" search="Validation in .NET: one rule for forms and APIs" />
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
