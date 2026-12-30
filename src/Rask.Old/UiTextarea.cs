using System.Linq.Expressions;
using Rask.Core.Forms;

namespace Rask.Old;

/// <summary>
/// Flux UI's textarea: <c>Ui.Textarea.Bind(() =&gt; m.Notes).Label("Order notes")</c>.
/// </summary>
/// <remarks>
/// A form control like <see cref="UiInput{T}" />: <c>Bind</c> two-way binds and drives the form's validation,
/// <c>Value</c> with <c>OnChange</c> leaves the value with the parent, and <c>Label</c> / <c>Description</c> /
/// <c>Badge</c> wrap it in a <see cref="UiField" />. The element is the <c>&lt;textarea&gt;</c> itself
/// (<c>data-ui-textarea</c>), four lines tall and resizable vertically unless told otherwise.
/// </remarks>
public sealed partial class UiTextarea<T> : Component, IFormControl<T>, IUiFormControl
{
    private const string Look =
        "[:where(&)]:block [:where(&)]:w-full [:where(&)]:p-3 [:where(&)]:rounded-lg [:where(&)]:text-base sm:text-sm shadow-xs disabled:shadow-none data-invalid:shadow-none";

    /// <inheritdoc cref="IUiFormControl.Label" />
    public string? Label { get; set; }

    /// <inheritdoc cref="IUiFormControl.Description" />
    public string? Description { get; set; }

    /// <inheritdoc cref="IUiFormControl.DescriptionTrailing" />
    public string? DescriptionTrailing { get; set; }

    /// <inheritdoc cref="IUiFormControl.Badge" />
    public string? Badge { get; set; }

    /// <summary>Shown while the textarea is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>
    ///     How many lines it shows — 4 unless set — or <see cref="UiTextareaRows.Auto" /> to grow with what is typed.
    /// </summary>
    /// <remarks>
    ///     Auto is CSS's <c>field-sizing: content</c>: no script, and where an engine has not shipped it the box
    ///     keeps the browser's two lines and scrolls.
    /// </remarks>
    public UiTextareaRows? Rows { get; set; }

    /// <summary>Which way the reader may drag it bigger. Vertically unless this says otherwise.</summary>
    public Ui.TextareaResize? Resize { get; set; }

    /// <inheritdoc cref="UiInput{T}.Invalid" />
    public bool? Invalid { get; set; }

    /// <inheritdoc cref="UiInput{T}.Disabled" />
    public bool? Disabled { get; set; }

    /// <inheritdoc cref="UiInput{T}.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiInput{T}.MinLength" />
    public int? MinLength { get; set; }

    /// <summary>Classes for the <c>&lt;textarea&gt;</c>.</summary>
    public string? Class { get; set; }

    /// <inheritdoc cref="Element.Id" />
    public string? Id { get; set; }

    /// <inheritdoc cref="IUiFormControl.ShowValidation" />
    public bool? ShowValidation { get; set; }

    /// <inheritdoc cref="IUiFormControl.AriaRequired" />
    public Fn<bool>? AriaRequired { get; set; }

    /// <inheritdoc cref="IFormControl{T}.Value" />
    public T? Value { get; set; }

    /// <inheritdoc cref="IFormControl{T}.OnChange" />
    public Callback<T> OnChange { get; set; }

    /// <inheritdoc cref="IFormControl{T}.Bind" />
    public Expression<Func<T>>? Bind { get; set; }

    /// <inheritdoc cref="IFormControl{T}.Validate" />
    public Validator<T>? Validate { get; set; }

    /// <inheritdoc cref="IFormControl{T}.AfterBind" />
    public Callback<T> AfterBind { get; set; }

    /// <summary>
    ///     Writes the model as the reader types, after a 150 ms pause, and validates then:
    ///     <c>Ui.Textarea.Bind(() =&gt; m.Title).Live()</c>. Flux's <c>wire:model.live</c>. Without it a bound
    ///     field says nothing until the next action, and its value travels with that — Flux's <c>wire:model</c>.
    /// </summary>
    public bool? Live
    {
        get => _timing.Live;
        set => _timing.Live = value;
    }

    /// <summary>
    ///     Binds when the reader leaves the field, and validates then:
    ///     <c>Ui.Textarea.Bind(() =&gt; m.Name).Blur()</c>. Flux's <c>wire:model.blur</c>.
    /// </summary>
    public bool? Blur
    {
        get => _timing.Blur;
        set => _timing.Blur = value;
    }

    /// <summary>
    ///     Binds as the reader types, once typing has paused for this long, and validates then:
    ///     <c>Ui.Textarea.Bind(() =&gt; m.Name).Debounce(300.Milliseconds)</c>. Flux's
    ///     <c>wire:model.live.debounce.300ms</c>.
    /// </summary>
    public TimeSpan? Debounce
    {
        get => _timing.Debounce;
        set => _timing.Debounce = value;
    }

    /// <summary>
    ///     Waits for the next action even in a form over an operation, which otherwise has the field commit as it is
    ///     left: <c>Ui.Textarea.Bind(() =&gt; m.Notes).Defer()</c>. Livewire's <c>wire:model.defer</c>. A <c>.Live()</c>,
    ///     <c>.Blur()</c> or <c>.Debounce(…)</c> beside it wins.
    /// </summary>
    public bool? Defer
    {
        get => _timing.Defer;
        set => _timing.Defer = value;
    }

    private BindTiming _timing;

    /// <inheritdoc cref="UiInput{T}.OnInput" />
    public Callback<string> OnInput { get; set; }

    // Nothing names it — no Id, no bound member, no label: an id of its own, not one every such textarea shares.
    private string? _ownId;

    string IUiFieldControl.ControlId => Id is null && Bind is null && Label is null
        ? _ownId ??= UiFieldId.Own(UiInstanceCounter.Next())
        : UiFieldId.Derive(this, Id, Bind, Label);

    LambdaExpression? IUiFieldControl.Bound => Bind;

    // Read-only, the browser lets nobody change the field, so its change and input handlers are not wired: a frame
    // that sends one was written by hand. Core does the same for a bound field (DrawnReadOnly); this is the unbound one.
    private Callback<TValue> Writable<TValue>(Callback<TValue> handler) => ReadOnly == true ? default : handler;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var field = UiWithField.For(this);
        var rows = Rows ?? 4;

        // Bind and Value are the two openings of Core's textarea, and both hand back the same element.
        var textarea = Bind is { } bind
            ? Textarea.Bind(bind).Validate(Validate).AfterBind(AfterBind).Live(Live).Blur(Blur).Debounce(Debounce).Defer(Defer)
            : Textarea.Value(Value).OnChange(Writable(OnChange));

        return field.Wrap(textarea
            .Id(field.ControlId)
            .OnInput(Writable(OnInput))
            .Placeholder(Placeholder)
            .Rows(rows.Count)
            .MinLength(MinLength)
            .Disabled(Disabled == true)
            .ReadOnly(ReadOnly == true)
            .Aria(field.Aria)
            .Attributes(UiInputLook.TextareaMarks(field.Invalid))
            .Class(
                Look,
                UiInputLook.Outline,
                rows.Count is null ? "field-sizing-content" : null,
                ResizeClass(Resize ?? Ui.TextareaResize.Vertical),
                KeptCase,
                Class));
    }

    // The case the bound field is kept in, so the textarea draws its text in it, as Ui.Input does.
    private string? KeptCase => Bind is { } bind ? UiInputLook.Case(RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))) : null;

    private static string ResizeClass(Ui.TextareaResize resize) => resize switch
    {
        Ui.TextareaResize.Horizontal => "resize-x",
        Ui.TextareaResize.Both => "resize",
        Ui.TextareaResize.None => "resize-none",
        _ => "resize-y",
    };
}
