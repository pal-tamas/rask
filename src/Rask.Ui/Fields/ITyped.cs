namespace Rask;

/// <summary>What a control that is typed into says of the typing, bound or not: a step of Core's input and textarea each.</summary>
internal interface ITyped
{
    bool? ReadOnly { get; }

    bool? Autofocus { get; }

    int? MinLength { get; }

    int? MaxLength { get; }

    string? Autocomplete { get; }

    Autocapitalize? Autocapitalize { get; }

    bool? Autocorrect { get; }

    bool? Spellcheck { get; }

    InputMode? InputMode { get; }

    EnterKeyHint? EnterKeyHint { get; }

    ElementRef? Ref { get; }

    Callback<KeyboardEvent> OnKeyDown { get; }

    Callback<FocusEvent> OnFocus { get; }

    Callback<FocusEvent> OnBlur { get; }
}
