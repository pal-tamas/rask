using System.Runtime.CompilerServices;
using Rask.Core.Routing;

namespace Rask.Core.Forms;

/// <summary>
///     Which page a form's model belongs to — the kit's <c>Ui.Form.Model(…)</c> says so as it is drawn — so a submit the
///     entry took closes a page drawn over its list (<c>[Over&lt;CompaniesPage&gt;]</c>) back to the list's address.
/// </summary>
internal static class FormHolders
{
    private static readonly ConditionalWeakTable<object, Component> Holders = [];

    /// <summary>Notes that <paramref name="model" /> is a form's model on <paramref name="holder" />.</summary>
    internal static void Hold(object model, Component holder) => Holders.AddOrUpdate(model, holder);

    /// <summary>A submit the entry took on a form over <paramref name="model" />: a page over a list goes back to it.</summary>
    internal static void Submitted(object model)
    {
        if (Holders.TryGetValue(model, out var holder) && OverRoutes.ListOf(holder.GetType()) is not null)
        {
            OverRoutes.Close(holder.GetType());
        }
    }
}
