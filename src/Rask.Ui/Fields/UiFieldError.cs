namespace Rask;

/// <summary>shadcn's <c>FieldError</c>: your words, or, in a field around a bound control, what the form refuses it for. Nothing while there is nothing to say.</summary>
public sealed partial class UiFieldError : Component
{
    /// <summary>Classes for the message.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        IEnumerable<Component?>? said = Children;
        if (said is null && FieldScope.Here?.Message is { } message)
        {
            said = [message];
        }

        return said?.Any() != true ? null : Div.Id(FieldScope.Here?.ErrorId).Role("alert").Class(UiLook.FieldError, Class).Data("slot", "field-error")[said];
    }
}
