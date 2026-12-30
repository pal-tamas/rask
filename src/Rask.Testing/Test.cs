// The probe is a root built from a runtime argument (the capture callback), not a chain a parent
// renders, so RASK014 does not apply to it.
#pragma warning disable RASK014

using Rask.Core;
using Rask.Core.Forms;

namespace Rask.Testing;

/// <summary>
///     Proves that the app says no: at the right field, in the form too, and to one of two people who change the same thing at the same
///     moment.
/// </summary>
/// <remarks>
///     <para>
///         A rule has two tests: that the aggregate refuses, and that the reader is told where they type.
///     </para>
///     <list type="table">
///         <listheader><term>Write</term><description>It proves</description></listheader>
///         <item><term><c>.At("Price")</c></term><description>that this field is refused, among others</description></item>
///         <item><term><c>.Only("Price")</c></term><description>that nothing else is</description></item>
///         <item><term><c>.Whole()</c></term><description>that the refusal is about no single field, as a <c>Conflict</c> is</description></item>
///     </list>
///     <para>
///         <c>Test.FormShows</c> puts the value into a real form over the request and looks for the sentence under the field. A form asks
///         the rules of a guarded method only for who may call it, so sign them in first.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>Assert.ThrowsAny&lt;Exception&gt;</c> around the call. It passes for a typing mistake in the test too: name the field, or the
///         refusal's type.
///     </para>
/// </remarks>
/// <example>
///     <code lang="cs">
/// Test.Refuses(() => UnitPrice.Create(-1m, "Price")).At("Price");
///
/// (await Test.Refuses(() => Product.Create(request))).Only("Name");
///
/// await Test.FormShows&lt;Product.CreateRequest&gt;(r => r.Price, -1m, "Must be at least 0.");
///
/// (await Test.Concurrently(
///     () => Product.Update(id, version, tea),
///     () => Product.Update(id, version, coffee))).Whole();
///     </code>
/// </example>
/// <page address="testing-refusals" title="Testing a refusal" group="Testing" order="4" steps="none" members="Test" search="Test validation rules and conflicts in C#" />
public static partial class Test
{
    /// <summary>
    ///     Hands <paramref name="capture" /> the <see cref="EditContext" /> of the form it stands in, at every drawing, for a check of what the
    ///     markup does not show: <c>Form.Model(model)[Input.Bind(() => model.Name), Test.EditContextProbe(c => form = c)]</c>.
    /// </summary>
    /// <param name="capture">Receives the ambient context during each render.</param>
    public static Component EditContextProbe(Action<EditContext> capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        return new EditContextProbe(capture);
    }
}
