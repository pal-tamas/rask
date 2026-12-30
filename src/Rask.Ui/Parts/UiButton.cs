namespace Rask;

/// <summary>What a reader presses: it does something, submits a form, or with an address goes somewhere.</summary>
/// <remarks>
///     <para><b>With Icon</b></para>
///     <para>Before the words or after them: the button spaces an icon by where it stands.</para>
///     <para><b>Spinner</b></para>
///     <para>A spinner is spaced as an icon is, by where it stands.</para>
///     <para><b>As Link</b></para>
///     <para>With an address it is a link: <c>Href</c> draws an <c>&lt;a&gt;</c> that looks as the button does, and assistive tech calls it a link. <c>Ui.Button.Outline.Href("/orders")["Orders"]</c></para>
/// </remarks>
public sealed partial class UiButton : IFormControlElement
{
    /// <summary>What pressing it does to the form it is in.</summary>
    public Ui.ButtonType? Type { get; set; }

    /// <summary>Whether it is disabled, so the browser refuses the press.</summary>
    public bool? Disabled { get; set; }

    /// <summary>The slot of a part that is this button: <c>alert-dialog-action</c>.</summary>
    internal string? As { get; set; }

    /// <summary>The class of a part that is this button, over the button's own.</summary>
    internal string? Over { get; set; }

    /// <summary>What it asks of the dialog, the menu or the popover it is written for.</summary>
    internal (string Name, string? Value)[]? Asks { get; set; }

    string IFormControlElement.Control => "Ui.Button";

    bool IFormControlElement.DrawnDisabled => Goal is null && DrawnDisabled.Is(Disabled, this);

    string? IFormControlElement.PostsUnder => Id;

    /// <inheritdoc />
    protected override string? ResolveClass() => string.Join(' ', new[] { Look, Over, Class }.Where(static c => c is not null));

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        if (As is not null)
        {
            data["slot"] = As;
        }

        UiDrawing.Space(Children);
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Goal is null)
        {
            AppendAttr(sb, "type", Type switch { Ui.ButtonType.Submit => "submit", Ui.ButtonType.Reset => "reset", _ => "button" });
            if (Disabled == true)
            {
                AppendAttr(sb, "disabled", null);
            }
        }

        foreach (var (name, value) in Asks ?? [])
        {
            AppendAttr(sb, name, value);
        }
    }

    /// <summary>The kit's own step: what the part around it needs of the press.</summary>
    internal UiButton Asking(params (string Name, string? Value)[] asks)
    {
        // The part around it may ask again, of the same button, with another answer: the last one holds.
        Asks = [.. (Asks ?? []).Where(b => !asks.Any(a => string.Equals(a.Name, b.Name, StringComparison.Ordinal))), .. asks];
        return this;
    }

    internal UiButton Drawn(string slot, string? over)
    {
        (As, Over) = (slot, over);
        return this;
    }
}
