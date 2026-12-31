namespace Rask;

/// <summary>shadcn's <c>Input</c> over a member.</summary>
/// <remarks>
///     The browser's own input for the member's type: a day is an input of type <c>date</c>, a moment <c>datetime-local</c>, a time <c>time</c>. A <c>decimal</c> is
///     typed in the reader's marks (<c>1 234,50</c> in Hungarian), to the decimals its rule allows. An <c>Upload</c> is the browser's file input: the file is
///     read as it is picked, so the form has it when it is submitted, and one its value object refuses, by type or size, is told under the field.
/// </remarks>
/// <typeparam name="T">The member's type: the text is read as one, and shown as one.</typeparam>
[RaskChainEntry("UiInput")]
public sealed partial class UiBoundInput<T> : UiBoundTextInput<T>
{
    private protected override HTMLInputElement<T> Shown(HTMLInputElement<T> input) => UiInput.Drawn(input, Class);

    /// <inheritdoc />
    protected override Component? Render() => typeof(T) == typeof(Rask.Values.Upload) ? File() : base.Render();

    private FieldShape? Shape => Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind)) : null;

    // The browser says itself which file was picked: a value it is given it does not take.
    private HTMLInputElement<string> File()
    {
        _ = Current();
        return UiInput.Drawn(Said(Input.Of<string>().Id(ControlId).Type(InputType.File).Accept(Shape?.Accept).Disabled(IsLocked).Aria(Names()).OnFiles(Picked)), Class);
    }

    // Refused by its name and size before a byte is read, else read while the browser still holds it.
    private async Task Picked(IReadOnlyList<IRaskFile> files)
    {
        if (files is not [var file, ..])
        {
            return;
        }

        var shape = Shape;
        var refused = shape?.FileRefusal?.Invoke(file.Name, file.Size);
        if (refused is null)
        {
            try
            {
                await Commit((T)(object)await Rask.Values.Upload.Read(file, shape?.MaxSize ?? Rask.Values.Upload.DefaultMaxSize, CancellationToken));
                return;
            }
            catch (IOException)
            {
                refused = RaskStrings.Get(RaskString.FileTooLarge, "The file is too large.");
            }
        }

        Refuse(refused);
    }
}
