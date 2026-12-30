namespace Parcels.Docs;

public sealed partial class CommandScrollableExample : Component
{
    protected override Component? Render() =>
        Ui.CommandDialog[
            Ui.DialogTrigger[Ui.Button.Outline.Class("w-fit")["Open Menu"]],
            Ui.Command[
                Ui.CommandInput.Placeholder("Type a command or search..."),
                Ui.CommandList[
                    Ui.CommandEmpty["No results found."],
                    Ui.CommandGroup.Heading("Navigation")[
                        Ui.CommandItem[Lucide.Home, Span["Home"], Ui.CommandShortcut["⌘H"]],
                        Ui.CommandItem[Lucide.Inbox, Span["Inbox"], Ui.CommandShortcut["⌘I"]],
                        Ui.CommandItem[Lucide.FileText, Span["Documents"], Ui.CommandShortcut["⌘D"]],
                        Ui.CommandItem[Lucide.Folder, Span["Folders"], Ui.CommandShortcut["⌘F"]]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("Actions")[
                        Ui.CommandItem[Lucide.Plus, Span["New File"], Ui.CommandShortcut["⌘N"]],
                        Ui.CommandItem[Lucide.FolderPlus, Span["New Folder"], Ui.CommandShortcut["⇧⌘N"]],
                        Ui.CommandItem[Lucide.Copy, Span["Copy"], Ui.CommandShortcut["⌘C"]],
                        Ui.CommandItem[Lucide.Scissors, Span["Cut"], Ui.CommandShortcut["⌘X"]],
                        Ui.CommandItem[Lucide.ClipboardPaste, Span["Paste"], Ui.CommandShortcut["⌘V"]],
                        Ui.CommandItem[Lucide.Trash, Span["Delete"], Ui.CommandShortcut["⌫"]]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("View")[
                        Ui.CommandItem[Lucide.LayoutGrid, Span["Grid View"]],
                        Ui.CommandItem[Lucide.List, Span["List View"]],
                        Ui.CommandItem[Lucide.ZoomIn, Span["Zoom In"], Ui.CommandShortcut["⌘+"]],
                        Ui.CommandItem[Lucide.ZoomOut, Span["Zoom Out"], Ui.CommandShortcut["⌘-"]]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("Account")[
                        Ui.CommandItem[Lucide.User, Span["Profile"], Ui.CommandShortcut["⌘P"]],
                        Ui.CommandItem[Lucide.CreditCard, Span["Billing"], Ui.CommandShortcut["⌘B"]],
                        Ui.CommandItem[Lucide.Settings, Span["Settings"], Ui.CommandShortcut["⌘S"]],
                        Ui.CommandItem[Lucide.Bell, Span["Notifications"]],
                        Ui.CommandItem[Lucide.HelpCircle, Span["Help & Support"]]
                    ],
                    Ui.CommandSeparator,
                    Ui.CommandGroup.Heading("Tools")[
                        Ui.CommandItem[Lucide.Calculator, Span["Calculator"]],
                        Ui.CommandItem[Lucide.Calendar, Span["Calendar"]],
                        Ui.CommandItem[Lucide.Image, Span["Image Editor"]],
                        Ui.CommandItem[Lucide.Code, Span["Code Editor"]]
                    ]
                ]
            ]
        ];
}
