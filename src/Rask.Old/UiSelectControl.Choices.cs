using Rask.Core.Forms;

namespace Rask.Old;

// Rows of another table handed to the select by `.Choices(…)`: the select draws them as its options, or asks for them
// as it asks `Search`, and fills in what a picker of rows wants unless the page says otherwise — a listbox with a
// search field, the catalog's "Choose...", and a clear button where choosing nothing is an answer.
//
// Not Flux's: an addition the owner approved (2026-11-06) for the picker both apps wrote of their own. Flux's select
// is the same, its options written out by the page.
public abstract partial class UiSelectControl<T>
{
    // What the last `.Choices(…)` said, and the step that said it; null for a select of options written as children.
    private UiChoosing? _choices;

    private UiChosen? Choosing => _choices?.Chosen;

    /// <summary>
    ///     The options the select draws: the rows <c>.Choices(…)</c> handed it, then the children the page wrote — or, for a
    ///     select of an enum or a code given neither nor a search, its members (<see cref="EnumOptions" />) or values.
    /// </summary>
    private IEnumerable<Component?>? Written
    {
        get
        {
            if (Choosing is { } choosing)
            {
                return [.. choosing.Rows, .. Children ?? []];
            }

            return Children ?? (Search is null ? CodeOptions() ?? EnumMembers() : null);
        }
    }

    // An enum's members as the options, each shown as its [Display(Name)], with an empty one first where one answer is
    // held and the member may hold none — what Ui.Field draws for the same member.
    private Component?[]? EnumMembers()
    {
        var options = EnumOptions.Of(typeof(T));
        if (options.Count == 0)
        {
            return null;
        }

        var none = !HoldsMany && Nullable.GetUnderlyingType(typeof(T)) is not null ? Ui.SelectOption.Key("").Value(null)[""] : null;
        return [none, .. options.Select(static option => Ui.SelectOption.Key(option.Value).Value(option.Value)[option.Label])];
    }

    /// <summary>The search the page answers: its own <see cref="Search" />, or the one <c>.Choices(…)</c> asks.</summary>
    private Fn<string, Task<IEnumerable<Component?>>>? Asked => Search ?? Choosing?.Find;

    /// <summary>What the select shows while nothing is picked: the page's words, or the catalog's for a filter or a select of rows.</summary>
    private string? Placeholding => Placeholder ?? UiChoices.Unpicked(NoneMeansAll, Choosing is not null);

    /// <summary>Whether a clear button is asked for: by the page, by a filter whose empty answer is all, or by rows a member that may hold nothing is bound to.</summary>
    private bool ClearsByItself => (Clearable ?? (NoneMeansAll == true ? true : Choosing?.MayBeEmpty)) == true;

    /// <summary>Whether a search field is asked for: by the page, or by rows, which a picker always searches.</summary>
    private bool SearchesByItself => Searchable ?? Choosing is not null;

    /// <summary>
    ///     Takes what <c>.Choices(…)</c> makes of the rows over what the last render made, and tells the render cache when
    ///     it is not that.
    /// </summary>
    private protected void Choose(Func<UiChosen?, object?, (UiChosen Chosen, bool Changed)> step) => (_choices ??= new UiChoosing()).Take(this, step);

    /// <summary>Pins rows before what <c>.Choices(…)</c> offers, and makes the rows again with them first.</summary>
    /// <param name="rows">The rows, a <c>Ui.Choice&lt;TValue&gt;[]</c> of the choices' own type.</param>
    /// <param name="control">The control, as a call site names it, for the message when no <c>.Choices(…)</c> came first.</param>
    private protected void Pin(object rows, string control) => (_choices ??= new UiChoosing()).Lead(this, rows, control);

    /// <inheritdoc />
    void ICarriesHandSteps.CarryTo(Component kept)
    {
        if (kept is UiSelectControl<T> other && _choices is { } mine)
        {
            mine.CarryTo(other, other._choices ??= new UiChoosing());
        }
    }

    /// <inheritdoc />
    void ICarriesHandSteps.ChainEnded() => _choices?.ChainEnded();
}
