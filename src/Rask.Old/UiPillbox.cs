using System.Linq.Expressions;
using Rask.Core.Forms;

namespace Rask.Old;

/// <summary>
///     Flux's <c>flux:pillbox</c>: several answers out of a list of options, each shown as a pill that can be
///     taken off again.
/// </summary>
/// <typeparam name="T">The type of one answer: what each option's <c>Value</c> is.</typeparam>
/// <remarks>
///     <para>
///     <c>Ui.Pillbox.Bind(() =&gt; model.Tags)</c> two-way binds a collection — a <c>List&lt;T&gt;</c>, a
///     <c>T[]</c>, a <c>HashSet&lt;T&gt;</c> — and infers <typeparamref name="T" /> from it;
///     <c>Ui.Pillbox.Values(tags).OnChange(…)</c> leaves the answers with the page. Options are children:
///     </para>
///     <code>
///     Ui.Pillbox.Bind(() =&gt; model.Tags).Placeholder("Choose tags...")[
///         tags.Select(tag =&gt; Ui.PillboxOption.Value(tag.Id)[tag.Name])
///     ]
///     </code>
///     <para>
///     It is the list <c>Ui.Select</c> draws, under another trigger: no script, a native <c>popover</c> placed
///     by CSS anchor positioning, the cursor, the search and the picking in C#. <c>.Searchable()</c> puts a
///     search field over the list; <c>.Combobox</c> puts the input among the pills.
///     </para>
/// </remarks>
public sealed partial class UiPillbox<T> : Component, IFormControl<ICollection<T>>, IUiFieldControl, IDeferredBind, ICarriesHandSteps
{
    private readonly int _instance = InstanceNumbers.Next();

    /// <summary>The answers, when the page holds them. Pair it with <see cref="OnChange" />.</summary>
    public ICollection<T>? Value { get; set; }

    /// <summary>Called with a new collection of answers when the page holds them.</summary>
    public Callback<ICollection<T>> OnChange { get; set; }

    /// <summary>The collection the pillbox reads and writes: Flux's <c>wire:model</c>.</summary>
    public Expression<Func<ICollection<T>>>? Bind { get; set; }

    /// <inheritdoc />
    // The id of the select it draws, which it hands on: a field around it finds the pillbox, not that select.
    string IUiFieldControl.ControlId => Id is null && Bind is null && Label is null
        ? FieldId.Own(_instance)
        : FieldId.Derive(this, Id, Bind, Label);

    /// <inheritdoc />
    LambdaExpression? IUiFieldControl.Bound => Bind;

    LambdaExpression? IDeferredBind.Bound => Bind;

    /// <summary>A rule for this field, run with the form's own.</summary>
    public Validator<ICollection<T>>? Validate { get; set; }

    /// <summary>Called after a pick has been written to the bound collection and validated.</summary>
    public Callback<ICollection<T>> AfterBind { get; set; }

    /// <summary>
    ///     Writes the model as soon as it is chosen, and validates then:
    ///     <c>Ui.Pillbox.Bind(() =&gt; m.Tags).Live()</c>. Flux's <c>wire:model.live</c>. Without it the choice is
    ///     written with the next action, and travels with that — Flux's <c>wire:model</c>.
    /// </summary>
    public bool? Live { get; set; }

    /// <summary>Shown while nothing is picked.</summary>
    public string? Placeholder { get; set; }

    /// <summary>
    ///     True for a filter whose empty answer is every row: the catalog's "All" while nothing is picked
    ///     (<see cref="Core.Globalization.RaskString.SelectAll" />) — <c>Ui.Pillbox.Bind(() =&gt; filter.VehicleIds).Choices(vehicles).NoneMeansAll()</c>.
    /// </summary>
    /// <remarks>As on <c>Ui.Select</c>, but the placeholder alone: removing the last pill is already the way back. A <see cref="Placeholder" /> wins.</remarks>
    public bool? NoneMeansAll { get; set; }

    /// <summary>Flux's <c>label</c>: wraps the pillbox in a field with this label over it.</summary>
    public string? Label { get; set; }

    /// <summary>Flux's <c>description</c>: help text between the label and the pillbox.</summary>
    public string? Description { get; set; }

    /// <summary>How tall the pillbox is while it holds one line of pills.</summary>
    public Ui.PillboxSize? Size { get; set; }

    /// <summary>The pills alone, or an input among them that narrows the list.</summary>
    public Ui.PillboxVariant? Variant { get; set; }

    /// <summary>True for a search field over the options.</summary>
    public bool? Searchable { get; set; }

    /// <summary>What the search field says while it is empty. "Search..." when unset.</summary>
    public string? SearchPlaceholder { get; set; }

    /// <summary>
    ///     False to leave every option in the list whatever is typed: the page filters, answering the input's
    ///     <c>OnInput</c> by rendering the options that match.
    /// </summary>
    public bool? Filter { get; set; }

    /// <summary>
    ///     The options for what is typed, answered by the page:
    ///     <c>.Search(async typed =&gt; (await Tag.Named(typed, 20)).Select(t =&gt; Ui.PillboxOption.Value(t.Id)[t.Name]))</c>.
    ///     As on <see cref="UiSelectControl{T}.Search" />: asked for <c>""</c> when the pillbox mounts, once typing
    ///     pauses and whenever the page hands over another search, and every picked option stays in the list while a
    ///     search does not find it.
    /// </summary>
    public Fn<string, Task<IEnumerable<Component?>>>? Search { get; set => UiAskedSearch.Take(this, ref field, value); }

    /// <summary>True for a pillbox that cannot be opened or changed.</summary>
    public bool? Disabled { get; set; }

    /// <summary>True for error styling the form did not ask for. A bound pillbox is invalid while its member holds a message.</summary>
    public bool? Invalid { get; set; }

    /// <summary>Classes for the call site, added to the pillbox's own.</summary>
    public string? Class { get; set; }

    /// <summary>The control's id. Unset, it is derived from the bound member or the label.</summary>
    public string? Id { get; set; }

    /// <summary>False to leave the bound member's message to a <c>Ui.Error</c> placed elsewhere.</summary>
    public bool? ShowValidation { get; set; }

    /// <inheritdoc cref="IUiFormControl.AriaRequired" />
    public Fn<bool>? AriaRequired { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        _choices?.Drawn();
        UiPillboxTrigger? trigger = null;
        UiPillboxSearch? search = null;
        // The rows `.Choices(…)` made come first, before the options and parts the page wrote.
        List<Component?> parts = [.. Choosing?.Rows ?? []];
        foreach (var child in Children ?? [])
        {
            switch (child)
            {
                case UiPillboxTrigger slot:
                    trigger = slot;
                    break;
                case UiPillboxSearch slot:
                    search = slot;
                    break;
                default:
                    parts.Add(UiPillboxParts.Translate(child));
                    break;
            }
        }

        if (search is not null || SearchPlaceholder is not null)
        {
            parts.Add(UiPillboxParts.Search(search, SearchPlaceholder));
        }

        var list = Bind is { } bind
            ? Ui.Select.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live)
            : Ui.Select.Values(Value).OnChange(OnChange);

        return list
            .Listbox
            .Multiple()
            .Placeholder(Placeholder ?? UiChoices.Unpicked(NoneMeansAll, Choosing is not null))
            .Label(Label)
            .Description(Description)
            .Size(Size == Ui.PillboxSize.Sm ? Ui.SelectSize.Sm : null)
            .Searchable(Searchable == true || search is not null || (Searchable is null && Choosing is not null && Variant != Ui.PillboxVariant.Combobox))
            .Filter(Filter)
            .Search(Search ?? Choosing?.Find)
            .Disabled(Disabled)
            .Invalid(Invalid)
            .Id(((IUiFieldControl)this).ControlId)
            .ShowValidation(ShowValidation)
            .AriaRequired(AriaRequired)
            .Class(Class)
            .AsPillbox(new UiPillboxFace
            {
                Combobox = Variant == Ui.PillboxVariant.Combobox,
                Trigger = trigger,
                Next = Search is null ? Choosing?.Next : null,
            })[parts];
    }
}
