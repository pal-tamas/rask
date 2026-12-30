namespace Rask;

/// <summary>shadcn's <c>FieldError</c>: your words, or, in a field around a bound control, what the form refuses it for. Nothing while there is nothing to say.</summary>
public sealed partial class UiFieldError : UiBlock
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private IEnumerable<Component?> Content => Children ?? (FieldScope.Here?.Message is { } message ? [message] : []);

    private bool IsDrawn => Content.Any();

    private static HTMLDivElement Root(HTMLDivElement message) => message.Id(FieldScope.Here?.ErrorId);
}
