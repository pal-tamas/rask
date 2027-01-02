namespace Rask;

/// <summary>What the kit's inputs and textareas share: they are typed into.</summary>
public abstract partial class UiTyped : UiPlain, ITyped
{
    /// <summary>Shown while it is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it is shown and can't be changed.</summary>
    public bool? ReadOnly { get; set; }

    /// <summary>Whether it takes the focus as it arrives.</summary>
    public bool? Autofocus { get; set; }

    /// <summary>The fewest characters the browser asks for before it submits.</summary>
    public int? MinLength { get; set; }

    /// <summary>The most characters it takes.</summary>
    public int? MaxLength { get; set; }

    /// <summary>What the browser may fill it with.</summary>
    public string? Autocomplete { get; set; }

    /// <summary>Whether the browser asks for it before it submits.</summary>
    public bool? Required { get; set; }

    /// <summary>What a phone's keyboard writes in capitals by itself: <c>None</c> for a user name.</summary>
    public Autocapitalize? Autocapitalize { get; set; }

    /// <summary>Whether the device may correct what is typed: <c>.Autocorrect(false)</c> for a name or a code.</summary>
    public bool? Autocorrect { get; set; }

    /// <summary>Whether the browser marks what it takes for a mistake: <c>.Spellcheck(false)</c>.</summary>
    public bool? Spellcheck { get; set; }

    /// <summary>Which keyboard a phone opens. A bound text opens its rule's: an address, a phone number.</summary>
    public InputMode? InputMode { get; set; }

    /// <summary>What a phone's Enter key is called: <c>Search</c>, <c>Send</c>.</summary>
    public EnterKeyHint? EnterKeyHint { get; set; }

    /// <summary>In a bound field: writes the member as the reader types.</summary>
    public bool? Live { get; set; }

    /// <summary>In a bound field: writes the member as the reader leaves it.</summary>
    public bool? Blur { get; set; }

    /// <summary>In a bound field: writes the member once the reader has paused for this long.</summary>
    public TimeSpan? Debounce { get; set; }

    /// <summary>In a bound field: writes the member with the next action only, in a form that writes it as the reader leaves it too.</summary>
    public bool? Defer { get; set; }

    /// <summary>A handle on it, to give to a script or to put the focus on.</summary>
    public ElementRef? Ref { get; set; }

    /// <summary>Runs with each key pressed in it.</summary>
    public Callback<KeyboardEvent> OnKeyDown { get; set; }

    /// <summary>Runs as the reader comes to it.</summary>
    public Callback<FocusEvent> OnFocus { get; set; }

    /// <summary>Runs as the reader leaves it.</summary>
    public Callback<FocusEvent> OnBlur { get; set; }
}
