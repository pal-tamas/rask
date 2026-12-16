using System.Diagnostics.CodeAnalysis;
using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask;

/// <summary>
///     Where <c>Ui.Form</c> starts: <c>.OnSubmit(() =&gt; Company.Update(Id, Name, City))</c>, a plain form over the component
///     that draws it, its fields the component's own members.
/// </summary>
[SuppressMessage("Performance", "CA1815", Justification = "A step of a chain, never compared.")]
[SuppressMessage("Performance", "CA1822", Justification = "Instance steps: `Ui.Form.OnSubmit(…)` is called on the start.")]
[SuppressMessage("Major Code Smell", "S2325", Justification = "Instance steps: `Ui.Form.OnSubmit(…)` is called on the start.")]
public readonly struct UiFormStart
{
    /// <summary>
    ///     A plain form whose submit is the visible call of an entry: <c>Ui.Form.OnSubmit(() =&gt; Company.Update(Id, Name,
    ///     City))[Ui.Field.Bind(() =&gt; Name), Ui.Select.Bind(() =&gt; City).Choices(cities), Ui.Button.Submit["Mentés"]]</c>.
    /// </summary>
    /// <remarks>
    ///     The form's model is the component that draws it, so a control binds its field or property — <c>decimal Amount;</c>
    ///     beside <c>Ui.Field.Bind(() =&gt; Amount)</c> — and a row a member of a list it holds. The entry's refusals land
    ///     under the field bound to the member of the name they give, case aside (<c>amount</c> under <c>Amount</c>,
    ///     <c>Parts[1].Quantity</c> under that row's control); the rest at the form, or in a toast. A number, a day or an
    ///     enum nobody typed shows empty and is refused as required. It asks before unsaved changes are lost;
    ///     <c>.ConfirmLeave(null)</c> turns that off. Every step of <c>Form.Model(m)</c> follows.
    /// </remarks>
    /// <param name="submit">The submit: the entry's call.</param>
    /// <returns>The form; its content goes in its indexer.</returns>
    public HTMLFormElement<Component> OnSubmit(Func<Task> submit)
    {
        ArgumentNullException.ThrowIfNull(submit);
        return Over(submit).OnSubmit(submit);
    }

    /// <summary>A plain form whose submit runs no task of its own: <c>Ui.Form.OnSubmit(() =&gt; Filter = Typed)</c>.</summary>
    /// <param name="submit">The submit.</param>
    /// <returns>The form; its content goes in its indexer.</returns>
    public HTMLFormElement<Component> OnSubmit(Action submit)
    {
        ArgumentNullException.ThrowIfNull(submit);
        return Over(submit).OnSubmit(submit);
    }

    private static HTMLFormElement<Component> Over(Delegate submit) =>
        Markup.Form.Model(Drawing(submit))
            .ConfirmLeave(RaskStrings.Get(RaskString.ConfirmLeaveQuestion, "Leave without saving?"));

    // The component whose Render draws the form — the one the submit belongs to.
    private static Component Drawing(Delegate submit) =>
        submit.Target as Component
        ?? (LiveRenderContext.RenderOwner(out _) is { } rendering and not Element ? rendering : null)
        ?? throw new InvalidOperationException(
            "Ui.Form.OnSubmit(…) draws a form over the component that renders it, and none is rendering. Call it from a component's Render.");
}
