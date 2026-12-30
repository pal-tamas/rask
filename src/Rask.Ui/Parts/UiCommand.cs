namespace Rask;

/// <summary>shadcn's <c>Command</c>: a search box over a list of commands. Typing narrows it, the arrows walk it, Enter runs the one that is lit.</summary>
/// <remarks>All of that is the browser's; the page hears the command that is run: <c>Ui.CommandItem.OnClick(Open)["Calendar"]</c>.</remarks>
public sealed partial class UiCommand : UiBlock
{
    private string? _own;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = new CommandScope(_own ??= "ui-command-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture));
        return Box("command", UiLook.Command, ("rask-command", "held"))[Context.Provide(scope)[Children ?? []]];
    }
}
