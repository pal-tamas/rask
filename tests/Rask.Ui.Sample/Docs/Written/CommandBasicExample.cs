namespace Parcels.Docs;

public sealed partial class CommandBasicExample : Component
{
    protected override Component? Render() =>
        Ui.CommandDialog[
            Ui.DialogTrigger[Ui.Button.Outline.Class("w-fit")["Open Menu"]],
            Ui.Command[
                Ui.CommandInput.Placeholder("Type a command or search..."),
                Ui.CommandList[
                    Ui.CommandEmpty["No results found."],
                    Ui.CommandGroup.Heading("Suggestions")[
                        Ui.CommandItem["Calendar"],
                        Ui.CommandItem["Search Emoji"],
                        Ui.CommandItem["Calculator"]
                    ]
                ]
            ]
        ];
}
