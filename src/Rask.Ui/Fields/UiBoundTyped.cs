namespace Rask;

/// <summary>What the kit's bound inputs and textareas share: they are typed into.</summary>
/// <typeparam name="T">The member's type.</typeparam>
public abstract partial class UiBoundTyped<T> : UiBound<T>, ITyped
{
    /// <inheritdoc cref="UiTyped.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiTyped.ReadOnly" />
    public bool? ReadOnly { get; set; }

    /// <inheritdoc cref="UiTyped.Autofocus" />
    public bool? Autofocus { get; set; }

    /// <inheritdoc cref="UiTyped.MinLength" />
    public int? MinLength { get; set; }

    /// <inheritdoc cref="UiTyped.MaxLength" />
    public int? MaxLength { get; set; }

    /// <inheritdoc cref="UiTyped.Autocomplete" />
    public string? Autocomplete { get; set; }

    /// <inheritdoc cref="UiTyped.Autocapitalize" />
    public Autocapitalize? Autocapitalize { get; set; }

    /// <inheritdoc cref="UiTyped.Autocorrect" />
    public bool? Autocorrect { get; set; }

    /// <inheritdoc cref="UiTyped.Spellcheck" />
    public bool? Spellcheck { get; set; }

    /// <inheritdoc cref="UiTyped.InputMode" />
    public InputMode? InputMode { get; set; }

    /// <inheritdoc cref="UiTyped.EnterKeyHint" />
    public EnterKeyHint? EnterKeyHint { get; set; }

    /// <inheritdoc cref="UiTyped.Live" />
    public bool? Live { get; set; }

    /// <inheritdoc cref="UiTyped.Blur" />
    public bool? Blur { get; set; }

    /// <inheritdoc cref="UiTyped.Debounce" />
    public TimeSpan? Debounce { get; set; }

    /// <inheritdoc cref="UiTyped.Defer" />
    public bool? Defer { get; set; }

    /// <inheritdoc cref="UiTyped.Ref" />
    public ElementRef? Ref { get; set; }

    /// <inheritdoc cref="UiTyped.OnKeyDown" />
    public Callback<KeyboardEvent> OnKeyDown { get; set; }

    /// <inheritdoc cref="UiTyped.OnFocus" />
    public Callback<FocusEvent> OnFocus { get; set; }

    /// <inheritdoc cref="UiTyped.OnBlur" />
    public Callback<FocusEvent> OnBlur { get; set; }
}
