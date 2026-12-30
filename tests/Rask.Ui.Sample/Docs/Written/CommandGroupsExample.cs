namespace Parcels.Docs;

public sealed partial class CommandGroupsExample : Component
{
    protected override Component? Render() =>
        Ui.CommandDialog[
            Ui.DialogTrigger[Ui.Button.Outline.Class("w-fit")["Open Menu"]],
            Ui.Command[
                Ui.CommandInput.Placeholder("Type a command or search..."),
                Ui.CommandList[
                    Ui.CommandEmpty["No results found."],
                    Ui.CommandGroup.Heading("Suggestions")[
                        Ui.CommandItem[Lucide.Calendar, Span["Calendar"]],
                        Ui.CommandItem[Lucide.Smile, Span["Search Emoji"]],
                        Ui.CommandItem[Lucide.Calculator, Span["Calculator"]]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("Settings")[
                        Ui.CommandItem[Lucide.User, Span["Profile"], Ui.CommandShortcut["⌘P"]],
                        Ui.CommandItem[Lucide.CreditCard, Span["Billing"], Ui.CommandShortcut["⌘B"]],
                        Ui.CommandItem[Lucide.Settings, Span["Settings"], Ui.CommandShortcut["⌘S"]]
                    ]
                ]
            ]
        ];
}
