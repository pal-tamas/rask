namespace Rask;

/// <summary>shadcn's <c>Command</c>: a search box over a list of commands. Typing narrows it, the arrows walk it, Enter runs the one that is lit.</summary>
/// <remarks>All of that is the browser's; the page hears the command that is run: <c>Ui.CommandItem.OnClick(Open)["Calendar"]</c>.</remarks>
public sealed partial class UiCommand : UiBlock
{
    private string? _own;

    private static HTMLDivElement Root(HTMLDivElement command) => command.Data("rask-command", "held");

    private Component Scoped(Component drawn) => Context.Provide(new CommandScope(_own ??= "ui-command-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)))[drawn];
}
