#!/usr/bin/env -S dotnet run
#:package Acornima.Extras@1.9.7
#:package Microsoft.CodeAnalysis.CSharp@5.3.0
#:property PublishAot=false
#:include jsx.cs
#:include props.cs
#:include examples.cs
#:include ../docs/parts.cs
#:include prose.cs
#:include docs.cs
#:include drawing.cs
#:include behaviour.cs
// Writes the pilot kit (src/Rask.Ui) from shadcn's published files in scripts/shadcn/snapshot: C# parts, their CSS in both looks,
// the icons, the examples in C#, and the comments the documentation is made of (scripts/docs/pages.cs).
//   dotnet run scripts/shadcn/generate.cs            writes
//   dotnet run scripts/shadcn/generate.cs -- --check writes nothing; exit 1 when a file differs from what the snapshot gives, or a part shadcn changed has a half by hand
//   dotnet run scripts/shadcn/generate.cs -- --hands prints what is by hand; -- --seen says a person has looked at the changed originals
// It stops, by name, on anything it has no line for: a Base UI piece missing from Tags and Hand, a class it can't place, a file whose
// SHA-256 is not the snapshot's, a class list that is not the one shadcn's site serves.
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Acornima;
using Acornima.Ast;
using Acornima.Jsx;
using Acornima.Jsx.Ast;
using static Jsx;

// ---- What a person decided, once --------------------------------------------------------------------------------------------------

// The order the CSS is written in: a part comes after the parts it is made of, so its own classes win over theirs.
string[] components =
[
    "separator", "button", "label", "input", "textarea", "input-group", "button-group", "field", "sheet", "dialog", "alert-dialog", "dropdown-menu",
    "table", "pagination", "empty", "select", "combobox", "popover", "calendar", "checkbox", "switch",
    "badge", "alert", "card", "tabs", "radio-group", "breadcrumb", "tooltip", "skeleton", "spinner", "item", "scroll-area", "progress",
    "collapsible", "accordion", "kbd", "native-select", "avatar", "aspect-ratio",
    "toggle", "toggle-group", "hover-card", "slider", "context-menu", "menubar", "input-otp", "command",
    "sidebar", "resizable", "toast", "drawer", "navigation-menu", "carousel",
    "bubble", "marker", "message", "attachment", "code-block", "trace", "message-scroller", "questionnaire",
    "chart",
];

// Of shadcn's, not here yet. Any other file of theirs that is in neither list stops the run.
string[] waiting = [];
// Of shadcn's, and no part here: two functions of React's that hand the page's direction down. A page of Rask's says it itself (DirectionGuide).
string[] guided = ["direction"];

string[] documented = [.. components, "data-table", "date-picker", "typography"]; // recipes, each with a page of its own
string[] guides = ["theming", "dark-mode", .. guided]; // what holds for all of them, first in the menu; each stands on a class of the site's kit, ThemingGuide
string[] looks = ["nova", "vega"];
string[] widths = ["sm", "md", "lg", "xl", "2xl"];

// The states shadcn gives a name of its own (tailwind.css), and the ones the kit does: all are `:where(…)`, which weighs nothing.
var twins = Regex.Matches(File.ReadAllText("scripts/shadcn/snapshot/shadcn/tailwind.css"), @"@custom-variant ([\w-]+) \{").Select(static m => m.Groups[1].Value).Concat(widths).Append("data-chosen").Append("native-checked").Append("data-starting-style").ToHashSet(StringComparer.Ordinal);

// The element a Base UI piece is when nothing but its look is asked of it, and the role Base UI gives it.
var tags = new Dictionary<string, (string Tag, string? Role)>(StringComparer.Ordinal)
{
    ["ButtonPrimitive"] = ("button", null), ["CommandPrimitive.Separator"] = ("div", "separator"), ["SeparatorPrimitive"] = ("div", "separator"),
    ["SheetPrimitive.Title"] = ("h2", null), ["SheetPrimitive.Description"] = ("p", null),
    ["DialogPrimitive.Title"] = ("h2", null), ["DialogPrimitive.Description"] = ("p", null),
    ["AlertDialogPrimitive.Title"] = ("h2", null), ["AlertDialogPrimitive.Description"] = ("p", null),
    ["PopoverPrimitive.Title"] = ("h2", null), ["PopoverPrimitive.Description"] = ("p", null),
    ["SelectPrimitive.Group"] = ("div", "group"), ["SelectPrimitive.GroupLabel"] = ("div", null), ["SelectPrimitive.Separator"] = ("div", "separator"),
    ["ComboboxPrimitive.GroupLabel"] = ("div", null), ["ComboboxPrimitive.Separator"] = ("div", "separator"),
    ["MenuPrimitive.Group"] = ("div", "group"), ["MenuPrimitive.GroupLabel"] = ("div", null), ["MenuPrimitive.Separator"] = ("div", "separator"),
    ["ContextMenuPrimitive.Group"] = ("div", "group"), ["ContextMenuPrimitive.GroupLabel"] = ("div", null), ["ContextMenuPrimitive.Separator"] = ("div", "separator"),
    ["ProgressPrimitive.Label"] = ("span", null), ["ProgressPrimitive.Track"] = ("div", null), ["ProgressPrimitive.Indicator"] = ("div", null),
    ["AvatarPrimitive.Root"] = ("span", null), ["AvatarPrimitive.Fallback"] = ("span", null),
    ["NavigationMenuPrimitive.List"] = ("ul", null), ["NavigationMenuPrimitive.Icon"] = ("span", null),
    ["DrawerPrimitive.Title"] = ("h2", null), ["DrawerPrimitive.Description"] = ("p", null),
    ["ToastPrimitive.Root"] = ("div", "dialog"), ["ToastPrimitive.Content"] = ("div", null), ["ToastPrimitive.Title"] = ("h2", null), ["ToastPrimitive.Description"] = ("p", null),
};

// Written by hand in src/Rask.Ui: the generator gives them their classes (UiLook.g.cs) and no type.
string[] hand =
[
    "Input", "Textarea", "Field", "FieldError", "FieldSeparator", // the bound controls and the message are Core's
    "Sheet", "SheetTrigger", "SheetClose", "SheetPortal", "SheetOverlay", "SheetContent",
    "Dialog", "DialogTrigger", "DialogClose", "DialogPortal", "DialogOverlay", "DialogContent", "DialogFooter",
    "AlertDialog", "AlertDialogTrigger", "AlertDialogPortal", "AlertDialogOverlay", "AlertDialogContent", "AlertDialogAction", "AlertDialogCancel",
    "DropdownMenu", "DropdownMenuPortal", "DropdownMenuTrigger", "DropdownMenuContent", "DropdownMenuItem",
    "Table", "PaginationLink", "PaginationPrevious", "PaginationNext", "PaginationEllipsis",
    "Popover", "PopoverTrigger", "PopoverContent", "Checkbox", "Switch",
    "Select", "SelectValue", "SelectTrigger", "SelectContent", "SelectItem",
    "Combobox", "ComboboxInput", "ComboboxContent", "ComboboxList", "ComboboxItem", "ComboboxEmpty",
    "ComboboxValue", "ComboboxTrigger", "ComboboxGroup", "ComboboxClear", /* the input draws it: ShowClear */ "ComboboxChips", "ComboboxChip", "ComboboxChipsInput",
    "Calendar", "CalendarDayButton",
    "DropdownMenuSub", "DropdownMenuSubTrigger", "DropdownMenuSubContent", "DropdownMenuCheckboxItem", "DropdownMenuRadioGroup", "DropdownMenuRadioItem",
    "InputGroupButton", "InputGroupInput", "InputGroupTextarea",
    "Tabs", "TabsList", "TabsTrigger", "TabsContent", "RadioGroup", "RadioGroupItem", "Tooltip", "TooltipTrigger", "TooltipContent",
    "ScrollArea", "Progress", "ProgressValue", "Collapsible", "CollapsibleTrigger", "CollapsibleContent",
    "Accordion", "AccordionItem", "AccordionTrigger", "AccordionContent", "NativeSelect", "NativeSelectOption", "NativeSelectOptGroup", "AvatarImage",
    "Toggle", "ToggleGroup", "ToggleGroupItem", "HoverCard", "HoverCardTrigger", "HoverCardContent", "Slider",
    "ContextMenu", "ContextMenuTrigger", "ContextMenuContent", "ContextMenuItem", "ContextMenuSub", "ContextMenuSubTrigger", "ContextMenuSubContent",
    "ContextMenuCheckboxItem", "ContextMenuRadioGroup", "ContextMenuRadioItem",
    "Menubar", "MenubarMenu", "MenubarTrigger", "MenubarContent", "MenubarItem", "MenubarSub", "MenubarSubTrigger", "MenubarSubContent",
    "MenubarCheckboxItem", "MenubarRadioGroup", "MenubarRadioItem",
    "SidebarProvider", "Sidebar", "SidebarTrigger", "SidebarRail", "SidebarInput", "SidebarGroupLabel", "SidebarGroupAction", "SidebarMenuButton", "SidebarMenuAction",
    "SidebarMenuSkeleton", "SidebarMenuSubButton",
    "ResizablePanelGroup", "ResizablePanel", "ResizableHandle",
    "InputOTP", "InputOTPSlot", "Command", "CommandDialog", "CommandInput", "CommandList", "CommandEmpty", "CommandGroup", "CommandItem",
    "ToastProvider", "ToastPortal", "createToastManager", "useToastManager", "ToastViewport", "ToastAction", "ToastClose", "ToastIcon", "ToastList", "Toaster",
    "AttachmentAction", "CodeBlockCopyButton", "CodeBlockContent", "CodeBlockLine", "TraceCollapsible", "TraceCollapsibleTrigger", "TraceCollapsibleContent",
    "MessageScrollerProvider", "MessageScroller", "MessageScrollerViewport", "MessageScrollerContent", "MessageScrollerItem", "MessageScrollerButton",
    "Questionnaire", "QuestionnaireProgress", "QuestionnaireItem", "QuestionnaireTitle", "QuestionnaireDescription", "QuestionnaireChoices", "QuestionnaireChoice", "QuestionnaireInput", "QuestionnaireError", "QuestionnairePrevious", "QuestionnaireSkip", "QuestionnaireNext", "QuestionnaireSubmit",
    "Drawer", "DrawerTrigger", "DrawerPortal", "DrawerClose", "DrawerOverlay", "DrawerContent",
    "NavigationMenu", "NavigationMenuItem", "NavigationMenuTrigger", "NavigationMenuContent", "NavigationMenuPositioner", "NavigationMenuLink",
    "Carousel", "CarouselContent", "CarouselItem", "CarouselPrevious", "CarouselNext",
    "ChartContainer", "ChartStyle", "ChartTooltipContent", "ChartLegendContent",
];

// Of these, the drawing is shadcn's all the same (drawing.cs), and only what they do is by hand: in the class they stand on, or under their piece's name.
string[] drawn =
[
    "DialogOverlay", "DialogContent", "DialogFooter", "AlertDialogOverlay", "AlertDialogContent", "SheetOverlay", "SheetContent",
    "Input", "SidebarInput", "Textarea", "InputGroupInput", "InputGroupTextarea", "Checkbox", "Switch", "RadioGroup", "RadioGroupItem", "NativeSelect", "NativeSelectOption", "NativeSelectOptGroup", "Toggle", "ToggleGroup", "ToggleGroupItem",
    "SidebarRail", "SidebarGroupLabel", "SidebarGroupAction", "SidebarMenuAction", "SidebarMenuSkeleton", "SidebarMenuSubButton", "SidebarMenuButton",
    "InputGroupButton", "AlertDialogAction", "AlertDialogCancel", "PaginationLink", "PaginationPrevious", "PaginationNext", "PaginationEllipsis",
    "DialogTrigger", "DialogClose", "SheetTrigger", "SheetClose", "AlertDialogTrigger", "PopoverTrigger", "PopoverContent",
    "SelectContent", "SelectItem", "ComboboxContent", "ComboboxItem",
    "DropdownMenuTrigger", "DropdownMenuContent", "DropdownMenuItem", "DropdownMenuCheckboxItem", "DropdownMenuRadioGroup", "DropdownMenuRadioItem",
    "DropdownMenuSub", "DropdownMenuSubTrigger", "DropdownMenuSubContent",
    "ContextMenuTrigger", "ContextMenuContent", "ContextMenuItem", "ContextMenuCheckboxItem", "ContextMenuRadioGroup", "ContextMenuRadioItem",
    "ContextMenuSub", "ContextMenuSubTrigger", "ContextMenuSubContent",
    "Tabs", "TabsList", "TabsTrigger", "TabsContent", "Accordion", "AccordionItem", "AccordionTrigger", "AccordionContent",
    "Collapsible", "CollapsibleTrigger", "CollapsibleContent", "HoverCardTrigger", "HoverCardContent", "TooltipTrigger", "TooltipContent",
    "Progress", "ProgressValue", "ScrollArea", "AvatarImage", "Table", "Field", "FieldSeparator", "FieldError", "SelectTrigger", "SelectValue",
    "Command", "CommandInput", "CommandList", "CommandEmpty", "CommandGroup", "CommandItem",
    "ComboboxTrigger", "ComboboxClear", "ComboboxList", "ComboboxEmpty", "ComboboxGroup", "ComboboxChips", "ComboboxChip", "ComboboxChipsInput",
    "Menubar", "MenubarTrigger", "MenubarContent", "MenubarItem", "MenubarCheckboxItem", "MenubarRadioGroup", "MenubarRadioItem",
    "MenubarSub", "MenubarSubTrigger", "MenubarSubContent",
    "ComboboxInput", "CommandDialog", "Slider", "InputOTP", "InputOTPSlot", "Calendar", "CalendarDayButton",
    "SidebarProvider", "Sidebar", "SidebarTrigger", "ResizablePanelGroup", "ResizablePanel", "ResizableHandle",
    "ToastViewport", "ToastAction", "ToastClose", "ToastIcon", "ToastList", "Toaster",
    "DrawerTrigger", "DrawerClose", "DrawerOverlay", "DrawerContent",
    "AttachmentAction", "CodeBlockCopyButton", "CodeBlockContent", "CodeBlockLine", "TraceCollapsible", "TraceCollapsibleTrigger", "TraceCollapsibleContent",
    "MessageScroller", "MessageScrollerViewport", "MessageScrollerContent", "MessageScrollerItem", "MessageScrollerButton",
    "Questionnaire", "QuestionnaireProgress", "QuestionnaireItem", "QuestionnaireTitle", "QuestionnaireDescription", "QuestionnaireChoices", "QuestionnaireChoice", "QuestionnaireInput", "QuestionnaireError", "QuestionnairePrevious", "QuestionnaireSkip", "QuestionnaireNext", "QuestionnaireSubmit",
    "NavigationMenu", "NavigationMenuItem", "NavigationMenuTrigger", "NavigationMenuContent", "NavigationMenuPositioner", "NavigationMenuLink",
    "Carousel", "CarouselContent", "CarouselItem", "CarouselPrevious", "CarouselNext",
    "ChartContainer", "ChartTooltipContent", "ChartLegendContent",
];

// What a Base UI piece is before anything is written by hand: its element, the role Base UI gives it, and the class a part made of it stands on.
var pieces = new Dictionary<string, Piece>(StringComparer.Ordinal)
{
    ["DialogPrimitive.Backdrop"] = new("button"), ["DialogPrimitive.Popup"] = new("div", null, "UiModalContent"),
    ["AlertDialogPrimitive.Backdrop"] = new("button"), ["AlertDialogPrimitive.Close"] = new("button"), ["AlertDialogPrimitive.Popup"] = new("div", null, "UiModalContent"),
    ["ComboboxPrimitive.Popup"] = new("div", null, "UiPickContent"), ["ComboboxPrimitive.Item"] = new("div", "option", "UiPickItem"), ["ComboboxPrimitive.ItemIndicator"] = new("span"),
    ["DialogPrimitive.Trigger"] = new("render", null, "UiOverlayTrigger"), ["AlertDialogPrimitive.Trigger"] = new("render", null, "UiOverlayTrigger"), ["DialogPrimitive.Close"] = new("render", null, "UiModalClose"),
    ["PopoverPrimitive.Trigger"] = new("render", null, "UiOverlayTrigger"), ["PopoverPrimitive.Popup"] = new("div", "dialog"), ["MenubarPrimitive.Root"] = new("div", "menubar"),
    ["TabsPrimitive.Root"] = new("div"), ["TabsPrimitive.List"] = new("div", "tablist"), ["TabsPrimitive.Tab"] = new("button", "tab", "UiPart"), ["TabsPrimitive.Panel"] = new("div", "tabpanel"),
    ["AccordionPrimitive.Root"] = new("div"), ["AccordionPrimitive.Item"] = new("details"), ["AccordionPrimitive.Header"] = new(""), ["AccordionPrimitive.Trigger"] = new("summary", null, "UiPart"),
    ["AccordionPrimitive.Panel"] = new("div"), ["CollapsiblePrimitive.Root"] = new("div", null, "UiDisclosure"), ["CollapsiblePrimitive.Trigger"] = new("render", null, "UiDisclosureTrigger"), ["CollapsiblePrimitive.Panel"] = new("div", null, "UiDisclosureContent"),
    ["PreviewCardPrimitive.Trigger"] = new("render", Around: "Markup.Span.TabIndex(0)"), ["PreviewCardPrimitive.Popup"] = new("div"), ["TooltipPrimitive.Trigger"] = new("render"), ["TooltipPrimitive.Popup"] = new("div", "tooltip"),
    ["TooltipPrimitive.Arrow"] = new("div"), ["ProgressPrimitive.Root"] = new("div", "progressbar"), ["ProgressPrimitive.Value"] = new("span", null, "UiPart"),
    ["ScrollAreaPrimitive.Root"] = new("div"), ["ScrollAreaPrimitive.Viewport"] = new("div"), ["ScrollAreaPrimitive.Corner"] = new(""), ["AvatarPrimitive.Image"] = new("img"),
    ["SelectPrimitive.Trigger"] = new("button", "combobox"), ["SelectPrimitive.Value"] = new("span"),
    ["CommandPrimitive.Root"] = new("div"), ["CommandPrimitive.Input"] = new("input", "combobox"), ["CommandPrimitive.List"] = new("div", "listbox"), ["CommandPrimitive.Empty"] = new("div", "presentation"),
    ["CommandPrimitive.Group"] = new("div", "group"), ["CommandPrimitive.Item"] = new("div", "option"),
    ["ComboboxPrimitive.Trigger"] = new("render"), ["ComboboxPrimitive.Clear"] = new("button"), ["ComboboxPrimitive.List"] = new("div", "listbox"), ["ComboboxPrimitive.Empty"] = new("div"),
    ["ComboboxPrimitive.Group"] = new("div", "group"), ["ComboboxPrimitive.Chips"] = new("div"), ["ComboboxPrimitive.Chip"] = new("div"), ["ComboboxPrimitive.ChipRemove"] = new("button"),
    ["ComboboxPrimitive.Input"] = new("input", "combobox"),
    ["InputPrimitive.Root"] = new("input"), ["CheckboxPrimitive.Root"] = new("input", "checkbox"), ["CheckboxPrimitive.Indicator"] = new(""), // the browser's own tick, drawn by the sheet
    ["SwitchPrimitive.Root"] = new("input", "switch"), ["SwitchPrimitive.Thumb"] = new(""), ["RadioGroupPrimitive.Root"] = new("div", "radiogroup"),
    ["RadioPrimitive.Root"] = new("input", "radio"), ["RadioPrimitive.Indicator"] = new(""), ["TogglePrimitive.Root"] = new("button"), ["ToggleGroupPrimitive.Root"] = new("div", "group"),
    ["SelectPrimitive.Popup"] = new("div", null, "UiPickContent"), ["SelectPrimitive.List"] = new("div", "listbox"), ["SelectPrimitive.Item"] = new("div", "option", "UiPickItem"),
    ["SliderPrimitive.Root"] = new("div"), ["SliderPrimitive.Control"] = new("div"), ["SliderPrimitive.Track"] = new("div"), ["SliderPrimitive.Indicator"] = new("div"), ["SliderPrimitive.Thumb"] = new("div"),
    ["ResizablePrimitive.Group"] = new("div"), ["ResizablePrimitive.Panel"] = new("div"), ["ResizablePrimitive.Separator"] = new("div", "separator"),
    ["ToastPrimitive.Viewport"] = new("div", "region"),
    ["MessageScrollerPrimitive.Root"] = new("div"), ["MessageScrollerPrimitive.Viewport"] = new("div", "region"), ["MessageScrollerPrimitive.Content"] = new("div", "log"), ["MessageScrollerPrimitive.Item"] = new("div"),
    ["MessageScrollerPrimitive.Button"] = new("button"),
    ["QuestionnairePrimitive.Root"] = new("form"), ["QuestionnairePrimitive.Progress"] = new("div", "progressbar"), ["QuestionnairePrimitive.Item"] = new("fieldset"), ["QuestionnairePrimitive.Title"] = new("render", Around: "Markup.Legend"),
    ["QuestionnairePrimitive.Description"] = new("render", Around: "Markup.P"), ["QuestionnairePrimitive.Choices"] = new("div"), ["QuestionnairePrimitive.Choice"] = new("label"), ["QuestionnairePrimitive.ChoiceInput"] = new("input"),
    ["QuestionnairePrimitive.ChoiceLabel"] = new("span"), ["QuestionnairePrimitive.ChoiceShortcut"] = new("span"), ["QuestionnairePrimitive.Input"] = new("input"), ["QuestionnairePrimitive.Error"] = new("p"),
    ["NavigationMenuPrimitive.Root"] = new("nav"), ["NavigationMenuPrimitive.Item"] = new("li"), ["NavigationMenuPrimitive.Trigger"] = new("button"), ["NavigationMenuPrimitive.Content"] = new("div"),
    ["NavigationMenuPrimitive.Positioner"] = new("div"), ["NavigationMenuPrimitive.Popup"] = new("nav"), ["NavigationMenuPrimitive.Viewport"] = new("div"), ["NavigationMenuPrimitive.Link"] = new("a", null, "UiLinkPart"),
    ["DrawerPrimitive.Trigger"] = new("render", null, "UiOverlayTrigger"), ["DrawerPrimitive.Close"] = new("render", null, "UiModalClose"), ["DrawerPrimitive.Backdrop"] = new("div", "presentation"),
    ["DrawerPrimitive.Viewport"] = new("div"), ["DrawerPrimitive.Popup"] = new("div", null, "UiModalContent"), ["DrawerPrimitive.Content"] = new("div"),
    ["SelectPrimitive.ItemText"] = new("span"), ["SelectPrimitive.ItemIndicator"] = new("span"), ["SelectPrimitive.Icon"] = new("svg"),
};

// A menu's pieces are the same whatever opens it.
foreach (var menu in new[] { "MenuPrimitive", "ContextMenuPrimitive" })
{
    pieces[menu + ".Trigger"] = new("render", null, "UiOverlayTrigger");
    pieces[menu + ".Popup"] = new("div", "menu", "UiMenuContent");
    pieces[menu + ".Item"] = new("div", null, "UiMenuRow");
    pieces[menu + ".CheckboxItem"] = new("div", null, "UiMenuCheckboxItem");
    pieces[menu + ".CheckboxItemIndicator"] = pieces[menu + ".RadioItemIndicator"] = new(null);
    pieces[menu + ".RadioGroup"] = new("div", "group", "UiMenuRadioGroup");
    pieces[menu + ".RadioItem"] = new("div", null, "UiMenuRadioItem");
    pieces[menu + ".SubmenuRoot"] = new("div", null, "UiMenuSub");
    pieces[menu + ".SubmenuTrigger"] = new("div", null, "UiMenuSubTrigger");
}

pieces["ContextMenuPrimitive.Trigger"] = new("div");

// The browser's own controls. Two classes draw each, plain and over a member, so its drawing is a method of its own.
var controls = new HashSet<string>(StringComparer.Ordinal)
{
    "Input", "SidebarInput", "Textarea", "InputGroupInput", "InputGroupTextarea", "Checkbox", "Switch", "RadioGroup", "RadioGroupItem", "NativeSelect", "NativeSelectOption", "NativeSelectOptGroup", "Toggle", "ToggleGroup", "ToggleGroupItem", "InputOTP", "InputOTPSlot", "Calendar",
};

// Parts of the kit that other parts of it are, with everything that can be said of them.
var open = new HashSet<string>(StringComparer.Ordinal) { "Button", "PaginationLink" };

// What a part stands on where its piece does not say it: shadcn draws the menu beside a row as a menu, and it opens in another way.
var standsOn = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["DropdownMenuSubContent"] = "UiMenuSubContent", ["ContextMenuSubContent"] = "UiMenuSubContent", ["MenubarSubContent"] = "UiMenuSubContent",
};

// Drawn by two components, plain and over a member, with state of their own: the class both draw with. Or a piece shadcn's file keeps to itself.
var drawnIn = new Dictionary<string, string>(StringComparer.Ordinal) { ["Slider"] = "SliderDrawing", ["ToastList"] = "ToastDrawing", ["ToastIcon"] = "ToastIconDrawing" };

// Props of shadcn's a part of Rask does not take: what they are for is known without them.
var leftOut = new Dictionary<string, string[]>(StringComparer.Ordinal)
{
    ["SidebarProvider"] = ["defaultOpen"], // open for who has never closed it: Open, or the member bound
    ["Sidebar"] = ["isMobile", "dir"], // on a phone the runtime shows the same markup as a sheet over the page
    ["SidebarTrigger"] = ["onClick"], // a step of every button
    ["SidebarMenuButton"] = ["isActive", "tooltip"], ["SidebarMenuSubButton"] = ["isActive"], // a link knows by its address whether it is lit; a tooltip is by hand
    ["FieldError"] = ["errors"], // a form's refusals are found by the field
    ["ComboboxContent"] = ["anchor"], // the list hangs from its own field
    ["Carousel"] = ["opts", "setApi", "plugins", "onKeyDownCapture"], // steps by hand: Align, Loop, OnSelect, Autoplay; the keys are the runtime's
    ["CodeBlockCopyButton"] = ["onClick", "copied"], // the browser copies in the press itself, and knows that it has
    ["Slider"] = ["value", "defaultValue", "min", "max"], // numbers of the class it is drawn in
    // What the chart tells them comes by the context, and what the page draws itself is by hand.
    ["ChartTooltipContent"] = ["active", "payload", "label", "labelFormatter", "formatter"], ["ChartLegendContent"] = ["payload"],
    // react-day-picker's: the page says them in C#, and the days are drawn by the browser.
    ["Calendar"] = ["classNames", "showOutsideDays", "captionLayout", "buttonVariant", "locale", "formatters", "components"], ["CalendarDayButton"] = ["day", "modifiers", "locale"],
    ["InputOTP"] = ["containerClassName"], ["InputOTPSlot"] = ["index", "isActive", "char", "hasFakeCaret"], // a cell is the browser's own input: its character, its caret and which one has the focus are the browser's
    ["ToastList"] = ["toastItem"], ["Toaster"] = ["toastManager"], // the toasts of the visit, which the drawing is handed one by one
    // The menu beside a row stands on the side where there is room.
    ["DropdownMenuSubContent"] = ["side", "align", "sideOffset", "alignOffset"], ["ContextMenuSubContent"] = ["side", "align", "sideOffset", "alignOffset"], ["MenubarSubContent"] = ["side", "align", "sideOffset", "alignOffset"],
};

// What a step is for, where shadcn's name for it does not say it.
var steps = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["SheetContent.side"] = "The side of the screen it comes from.",
    ["Sidebar.side"] = "The side of the page it stands on.", ["Sidebar.variant"] = "How it stands beside the page: against its edge, <c>.Floating</c> over it, or <c>.Inset</c>, where the page is the card.",
    ["Sidebar.collapsible"] = "What closing it leaves: nothing, or with <c>.Icon</c> its icons. <c>.None</c> can't be closed.",
    ["size"] = "How large it is.",
    ["showOnHover"] = "Whether it is seen only while the pointer or the keyboard is on its row; a phone always shows it.", ["showIcon"] = "Whether the row has an icon.", ["withHandle"] = "Whether a grip is drawn on it.",
    ["inset"] = "Whether its words are indented, in line with rows that have an icon.",
    ["variant"] = "How it is drawn.", ["variant=destructive"] = "How it is drawn: <c>.Destructive</c> for what can't be undone.",
    ["TabsList.variant"] = "How it is drawn: <c>.Line</c> underlines the chosen tab in place of a filled one.", ["Tabs.orientation"] = "Whether the tabs stand over the panels, or, <c>.Vertical</c>, beside them.",
    ["Field.orientation"] = "Label over the control, or, <c>.Horizontal</c>, beside it.",
    ["isActive"] = "Whether it is the page shown.", ["text"] = "Its words.",
    ["orientation"] = "Which way it lies.", ["showRemove"] = "Whether its cross is drawn.",
    ["showTrigger"] = "Whether the button that opens the list is drawn.", ["showClear"] = "Whether what is chosen can be cleared with a button.", ["disabled"] = "Whether it takes no input.",
    ["title"] = "Its name for a screen reader; nothing is drawn.", ["description"] = "What it is for, for a screen reader.",
    ["showCloseButton"] = "Whether it has a button that closes it.",
    ["side"] = "The side of what opened it that it opens on.", ["align"] = "Which edge of what opened it that it lines up with.",
    ["sideOffset"] = "How many pixels it keeps from what opened it.", ["alignOffset"] = "How many pixels it is moved along what opened it.",
    ["alignItemWithTrigger"] = "Whether the chosen row opens over the trigger, its words where the trigger's stand, with a mouse and where there is room.",
};

// Of these, `x ? "…" : "…"` and `x && "…"` in a class list are rules of their own, -when and -else: the part written by hand asks the question.
string[] forks = ["Sidebar", "SidebarMenuAction", "CarouselContent", "CarouselItem", "CarouselPrevious", "CarouselNext", "ChartTooltipContent", "ChartLegendContent"];

// Parts with nothing to be in Rask: what they do is there without them. An example is written without them.
string[] nothing =
[
    "ScrollBar", // the browser's own bar shows on whichever side the content runs over
    "TooltipProvider", // it hands a delay down, and there is none
    "SelectScrollUpButton", "SelectScrollDownButton", // the list scrolls under the wheel, the finger and the keys, as every list of the browser
    "ComboboxCollection", // the rows of a group are written in it
    "ToastProvider", "createToastManager", "useToastManager", // toasts are said with Toast.Show, from anywhere
    "ToastPortal", "DrawerPortal", "DropdownMenuPortal", "SheetPortal", "DialogPortal", "AlertDialogPortal", "ContextMenuPortal", "MenubarPortal", // the browser's top layer is where a popup is
];

// Of the engines still to come: their classes are written, no type is.
string[] later = [];

// Props that mean something else in Rask, and ones a part does not take.
var inputTypes = new Dictionary<string, string>(StringComparer.Ordinal) { ["email"] = "Email", ["password"] = "Password", ["file"] = "File", ["tel"] = "Tel", ["text"] = "Text", ["date"] = "Date", ["url"] = "Url", ["number"] = "Number", ["search"] = "Search", ["time"] = "Time" };

// States Core or the browser says in another way than Base UI does.
var says = new Dictionary<string, (string From, string To)[]>(StringComparer.Ordinal)
{
    // Rows Base UI focuses as the pointer goes over them. Core lights the row and leaves the focus where it was.
    ["SelectItem"] = [("focus:", "data-highlighted:")], ["DropdownMenuItem"] = [("focus:", "data-highlighted:")],
    ["DropdownMenuCheckboxItem"] = [("focus:", "data-highlighted:")], ["DropdownMenuRadioItem"] = [("focus:", "data-highlighted:")],
    ["DropdownMenuSubTrigger"] = [("focus:", "data-highlighted:")],
    // The thumb's focus is its input's, the browser's own.
    ["Slider"] = [("focus-visible:", "has-focus-visible:"), ("disabled:", "has-disabled:")],
    ["ContextMenuItem"] = [("focus:", "data-highlighted:")], ["ContextMenuCheckboxItem"] = [("focus:", "data-highlighted:")],
    ["ContextMenuRadioItem"] = [("focus:", "data-highlighted:")], ["ContextMenuSubTrigger"] = [("focus:", "data-highlighted:")],
    ["MenubarItem"] = [("focus:", "data-highlighted:")], ["MenubarCheckboxItem"] = [("focus:", "data-highlighted:")],
    ["MenubarRadioItem"] = [("focus:", "data-highlighted:")], ["MenubarSubTrigger"] = [("focus:", "data-highlighted:")],
    ["SidebarMenuButton"] = [("data-open:", "aria-expanded:")],
    ["TabsTrigger"] = [("data-active:", "data-chosen:")],
    // The browser's own checkbox and radio: ticked is :checked.
    ["Checkbox"] = [("data-checked:", "native-checked:"), ("aria-checked:", "native-checked:")], ["RadioGroupItem"] = [("data-checked:", "native-checked:"), ("aria-checked:", "native-checked:")],
    ["Switch"] = [("data-checked:", "native-checked:"), ("data-unchecked:", "not-native-checked:"), ("data-disabled:", "disabled:")], ["FieldLabel"] = [("has-data-checked:", "has-native-checked:")],
    // Of drawers in one another the outer one is an ancestor of the inner one's parts here, where Base UI moves each to the end of the page: they are told of their own.
    ["DrawerSwipeHandle"] = [("group-data-nested-drawer-open/drawer-popup:", "data-nested-drawer-open:"), ("group-data-nested-drawer-swiping/drawer-popup:", "data-nested-drawer-swiping:")],
    ["DrawerContent"] = [("group-data-nested-drawer-open/drawer-popup:", "data-nested-drawer-open:"), ("group-data-nested-drawer-swiping/drawer-popup:", "data-nested-drawer-swiping:"), ("group-data-swiping/drawer-popup:", "data-swiping:")],
    // Core lights the command, and says so by its own name.
    ["CommandItem"] = [("data-selected:", "data-highlighted:")], ["CommandShortcut"] = [("group-data-selected/", "group-data-active/")],
    // A cell is an input of its own: the one the reader is in has the focus, and the browser draws the caret in it.
    ["InputOTPSlot"] = [("data-[active=true]:", "focus:")],
    // The browser's own <details> opens, and its <summary> has no aria-expanded to read.
    ["AccordionTrigger"] = [("group-aria-expanded/accordion-trigger:", "[details[open]>summary_&]:")],
};

// What recharts' own parts are for, in a chart of the kit.
var aliases = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["ChartTooltip"] = "it follows the pointer, and shows the <c>Ui.ChartTooltipContent</c> it is given.", ["ChartLegend"] = "it stands under the chart, and shows the <c>Ui.ChartLegendContent</c> it is given.",
};

// What a part asks of the runtime, where shadcn's has a handler of its own.
var asks = new Dictionary<string, string[]>(StringComparer.Ordinal)
{
    ["InputGroupAddon"] = ["rask-focus"], // a press on it is a press in the group's input
};

// Of the parts that are a link, the ones that are a button when a press on them does something: shadcn's `render={<button onClick={…} />}`.
string[] presses = ["Marker", "BubbleContent", "AttachmentTrigger"];

// The parts that are a link when they are given an address: Base UI is handed an <a> to draw them with.
string[] links = ["Button", "Badge", "BreadcrumbLink", "Item", "SidebarMenuButton", "SidebarMenuSubButton", "NavigationMenuLink", .. presses];

// Words a part says by itself, in the reader's language.
var spoken = new Dictionary<string, string>(StringComparer.Ordinal) { ["Loading"] = "SelectLoading", ["breadcrumb"] = "BreadcrumbNavigation", ["More"] = "BreadcrumbMore", ["pagination"] = "PaginationNavigation", ["Close"] = "ModalClose", ["Toggle Sidebar"] = "SidebarToggle", ["More pages"] = "PaginationMore",
    ["Go to previous page"] = "PaginationPreviousLabel", ["Go to next page"] = "PaginationNextLabel", ["Command Palette"] = "CommandName", ["Close toast"] = "ToastClose", ["Copy"] = "CodeBlockCopy", ["Scroll to end"] = "MessagesToEnd", ["Scroll to start"] = "MessagesToStart", ["Search for a command to run..."] = "CommandDescription", ["Skip"] = "QuestionnaireSkip", ["Submit"] = "QuestionnaireSubmit", ["Previous"] = "PaginationPreviousText", ["Next"] = "PaginationNextText", ["carousel"] = "CarouselRole", ["slide"] = "CarouselSlideRole", ["Previous slide"] = "CarouselPrevious", ["Next slide"] = "CarouselNext",
};

// What takes a part's look without being written: a form whose own children are fields lays them out as shadcn's FieldGroup does.
var stands = new Dictionary<string, string>(StringComparer.Ordinal) 
{
    ["field-group"] = "form:has(> [data-slot=field])",
    // The dot of the browser's own radio is the box's ::before.
    ["radio-group-indicator-icon"] = "input[data-slot=radio-group-item]:checked::before",
};

// Parts that are components of several elements: their data-* and aria-* are pairs, not an element's steps.
string[] plain =
[
    "Field", "Input", "Textarea", "Checkbox", "Switch", "InputGroupInput", "InputGroupTextarea", "RadioGroup", "RadioGroupItem", "NativeSelect", "Tabs", "TabsList", "Table",
    "Toggle", "ToggleGroup", "ToggleGroupItem", "Slider", "InputOTP", "InputOTPSlot", "Command", "CommandInput", "CommandGroup", "CommandItem", "HoverCardContent", "ContextMenuTrigger",
    "SidebarProvider", "Sidebar", "SidebarTrigger", "SidebarInput",
    "ResizablePanelGroup", "ResizablePanel", "ResizableHandle",
    "TabsContent", "TooltipContent", "ComboboxInput", "SelectTrigger", "ScrollArea", "Progress",
    "Questionnaire", "QuestionnaireProgress", "QuestionnaireItem", "QuestionnaireTitle", "QuestionnaireDescription", "QuestionnaireChoices", "QuestionnaireChoice", "QuestionnaireInput", "QuestionnaireError", "Collapsible", "CollapsibleContent", "Accordion", "AccordionItem", "AccordionContent",
];

// Icon names lucide-react keeps under another name than lucide-static's file.
var iconAliases = File.ReadAllLines("scripts/shadcn/icon-aliases.txt").Where(static l => l.Length > 0 && l[0] != '#').Select(static l => l.Split(' ')).ToDictionary(static l => l[0], static l => l[1], StringComparer.Ordinal);

// Classes shadcn's CLI, not Tailwind, gives a meaning: a word for a feature the pilot leaves out, or a font hook.
string[] cliWords = ["cn-menu-target", "cn-menu-translucent", "cn-rtl-flip"];

// What tailwind-merge takes out of a part's classes because a later one says the same: read off the files shadcn's site serves.
var merged = new HashSet<(string Look, string Part, string Word)>();

// The blocks examples.cs can't read yet. One it can is taken out of here, which the run asks for.
string[] blocksLater = ["dashboard-01", "sidebar-09", "sidebar-10", "sidebar-11"];

// The drawing on shadcn's card is no code a phone can read. This one is: https://rask.sh, in version 1 at level L.
string[] qrCode =
[
    "111111100100101111111",
    "100000100111001000001",
    "101110101100101011101",
    "101110100101101011101",
    "101110100010001011101",
    "100000100000001000001",
    "111111101010101111111",
    "000000001100100000000",
    "111011111110111000100",
    "011001011010101110001",
    "101100100111110010111",
    "110100011101100010010",
    "110110110011010101000",
    "000000001001110110011",
    "111111101000100010111",
    "100000101110100110001",
    "101110101110000001010",
    "101110100101110011010",
    "101110101101111010101",
    "100000101010100010010",
    "111111101110110011011",
];

// What shadcn's cards say of somebody's product, and what ours say there.
var cardWords = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["Vanguard"] = "World Index", ["S&P 500 VOO"] = "Large Companies", ["Apple AAPL"] = "Green Energy", ["Realty Income"] = "Town Houses",
    ["on Spotify,\n              Apple Music, and more."] = "wherever they listen.", ["Scan to connect your mobile device"] = "Read this on your phone", ["Connect device QR code"] = "QR code that leads to rask.sh",
    ["Open the Ledger mobile app and scan this code to link your device."] = "Point its camera at this code. It leads to rask.sh.",
};

// ---- The run ----------------------------------------------------------------------------------------------------------------------

const string Snapshot = "scripts/shadcn/snapshot";
// Every icon of Lucide's by lucide-static's name for it, and what its <svg> holds.
var icons = new SortedDictionary<string, string>(File.ReadLines($"{Snapshot}/lucide-static/icons.txt").Select(static line => line.Split(' ', 2)).ToDictionary(static icon => icon[0], static icon => icon[1], StringComparer.Ordinal), StringComparer.Ordinal);
const string Kit = "src/Rask.Ui";
const string Site = "src/Rask.Site.Kit"; // the kit's pages and examples
var check = args.Contains("--check");
var stops = new List<string>();
var missing = 0;
var used = new HashSet<string>(StringComparer.Ordinal); // lines of the tables above that something asked for
var output = new SortedDictionary<string, string>(StringComparer.Ordinal);
VerifySnapshot();

var styles = looks.ToDictionary(static look => look, look => Rules(File.ReadAllText($"{Snapshot}/shadcn/styles/{look}.css")));
var within = looks.ToDictionary(static look => look, look => Conditions(File.ReadAllText($"{Snapshot}/shadcn/styles/{look}.css")));
var parts = new List<Part>();
foreach (var component in components)
{
    parts.AddRange(Read(component));
}

var byName = parts.ToDictionary(static p => p.Name, StringComparer.Ordinal);
var hands = File.Exists("scripts/shadcn/hand.json") ? JsonNode.Parse(File.ReadAllText("scripts/shadcn/hand.json"))!.AsObject() : [];
var drawings = new DrawingTables(byName, pieces, new HandCode(KitFiles().Select(File.ReadAllText)), nothing.ToHashSet(StringComparer.Ordinal), open, controls, standsOn, drawnIn, leftOut, steps, Spoken, IconName, static p => File.ReadAllText($"{Snapshot}/shadcn/ui/{p.Component}.tsx"));
var known = hand.Concat(later).ToHashSet(StringComparer.Ordinal);
foreach (var stale in known.Where(name => !byName.ContainsKey(name)))
{
    stops.Add($"{stale} has a line in the table and is no longer a part of shadcn's.");
}

stops.AddRange(Directory.EnumerateFiles($"{Snapshot}/shadcn/ui", "*.tsx").Select(static f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal).Where(name => !components.Contains(name) && !waiting.Contains(name) && !guided.Contains(name)).Select(static name => $"shadcn has a component more, {name}: put it in components."));
CrossCheck();
CheckHands();
WriteCss();
WriteParts();
WriteLook();
WriteIcons();
output["src/Rask.Core/Resources/rask-hooks/lib/message-scroller.ts"] = Behaviour.Of($"{Snapshot}/shadcn/react/message-scroller", Behaviour.MessageScroller, "react-hooks", "USER_SCROLL_KEYS", "useMessageScrollerController");
output["src/Rask.Core/Resources/rask-hooks/lib/questionnaire.tsx"] = Behaviour.Of($"{Snapshot}/shadcn/react/questionnaire", Behaviour.Questionnaire, "react-components",
    [.. new[] { "Root", "Progress", "Item", "Title", "Description", "Choices", "Choice", "ChoiceInput", "ChoiceLabel", "ChoiceShortcut", "Input", "Error", "Previous", "Skip", "Next", "Submit" }.Select(static part => "Questionnaire" + part)]);
var kit = new PartsCode(KitFiles().Select(File.ReadAllText)
    .Concat(output.Where(static o => o.Key.EndsWith(".cs", StringComparison.Ordinal)).Select(static o => o.Value)), stops);
var tables = new ExampleTables(byName, nothing, later, [.. links, "DropdownMenuItem"], presses, plain, inputTypes, IconName, HasIcon, documented);
var prose = new Prose([.. documented, .. guides], stops);
var examples = WriteExamples();
var front = WriteCards();
var blocks = WriteBlocks();
var listed = new List<(int Group, string Address, string Line)>();
WriteComments();
WriteIndex();

// For prove.cs: each rule as our class, and as the classes shadcn's site would have put in the markup.
if (args is ["--yardstick", var yardstick])
{
    File.WriteAllText(yardstick, new JsonObject(parts.SelectMany(static p => p.Rules.Select(r => (p.Name, Rule: r))).DistinctBy(static p => p.Rule.Name).Select(p => KeyValuePair.Create(p.Rule.Name, (JsonNode?)new JsonObject(
        looks.Select(look => KeyValuePair.Create(look, (JsonNode?)string.Join(' ', p.Rule.Words.SelectMany(w => Expand(look, w)).Concat(within[look][p.Rule.Name].SelectMany(static c => c.Words.Select(w => $"[&{c.When.Replace(' ', '_')}]:{w}"))).Where(w => !merged.Contains((look, p.Name, w))).Select(static w => w == "cn-font-heading" ? "font-heading" : w).Select(w => InOurWords(p.Name, w)))))
            .Append(KeyValuePair.Create("ours", (JsonNode?)p.Rule.Class)))))).ToJsonString());
    return 0;
}

Unused();
if (stops.Count > 0)
{
    Console.Error.WriteLine(string.Join('\n', stops.Distinct().Select(static stop => "STOP " + stop)));
    return 1;
}

// What is by hand, why, and how much of it: a table for a person.
if (args.Contains("--hands"))
{
    var kitCode = new HandCode(KitFiles().Select(File.ReadAllText));
    Console.WriteLine("| part | drawn from the source | by hand | lines | what is by hand |\n|---|---|---|---:|---|");
    foreach (var part in parts.Where(p => hand.Contains(p.Name) && !nothing.Contains(p.Name)))
    {
        var files = HandFiles(part.Name);
        Console.WriteLine($"| {part.Name} | {(drawn.Contains(part.Name) ? "yes" : (string?)hands[part.Name]?["why"] is { } why && why.StartsWith("STILL", StringComparison.Ordinal) ? "no" : "draws no element there")} | {string.Join(", ", files.Select(Path.GetFileName))} | {files.Sum(Lines)} | {(files.Length == 0 ? "" : (string?)hands[part.Name]?["why"])} |");
    }

    Console.WriteLine("\nWhat several of them stand on, by hand once:\n\n| class | lines | what it does |\n|---|---:|---|");
    foreach (var file in KitFiles().Where(static f => f.Contains("Primitive", StringComparison.Ordinal) || Path.GetFileName(f) is "Kit.cs" || Path.GetFileNameWithoutExtension(f) is "UiModal" or "UiModalClose" or "UiModalContent" or "UiOverlayTrigger" or "UiPopup"
        || (Path.GetFileNameWithoutExtension(f) is { } n && (n.StartsWith("UiMenu", StringComparison.Ordinal) && !n.StartsWith("UiMenubar", StringComparison.Ordinal) || n.StartsWith("UiPick", StringComparison.Ordinal) || n is "UiSidebarPress" or "UiSidebarRow" or "UiTextInput" or "UiTextBox" or "UiToggled"))))
    {
        Console.WriteLine($"| {Path.GetFileNameWithoutExtension(file)} | {Lines(file)} | {Regex.Replace(kitCode.About(Path.GetFileNameWithoutExtension(file)) ?? "", @"</?\w+[^>]*>|\s+", static m => m.Value.Trim().Length == 0 ? " " : "")} |");
    }

    static int Lines(string file) => File.ReadLines(file).Count(static l => l.Trim() is { Length: > 0 } code && !code.StartsWith("//", StringComparison.Ordinal));

    return 0;
}

var changed = 0;
var folders = new[] { $"{Kit}/Generated", $"{Kit}/Styles/generated", $"{Site}/Generated" };
foreach (var (path, text) in output)
{
    if (!File.Exists(path) || File.ReadAllText(path) != text)
    {
        changed++;
        Console.WriteLine((check ? "differs: " : "wrote: ") + path);
        if (!check)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, text);
        }
    }
}

foreach (var orphan in folders.Where(Directory.Exists).SelectMany(static f => Directory.EnumerateFiles(f)).Select(static f => f.Replace('\\', '/')).Where(f => !output.ContainsKey(f)))
{
    changed++;
    Console.WriteLine((check ? "not generated: " : "deleted: ") + orphan);
    if (!check)
    {
        File.Delete(orphan);
    }
}

var generated = parts.Where(p => !known.Contains(p.Name)).ToList();
Console.WriteLine($"parts: {parts.Count}, generated whole {generated.Count}, by hand over generated classes {parts.Count(p => hand.Contains(p.Name))}, classes only for now {parts.Count(p => later.Contains(p.Name))}");
Console.WriteLine($"rules: {parts.Sum(static p => p.Rules.Count)} for each look; examples: {examples.Written.Count}, not translated {examples.Skipped.Count}: {string.Join("; ", examples.Skipped)}");
Console.WriteLine($"blocks: {blocks}, still to come {blocksLater.Length}");
Console.WriteLine($"cards of the front page: {front.Written.Count}, left out {front.Skipped.Count}: {string.Join("; ", front.Skipped)}");
Console.WriteLine($"sentences as they are {prose.AsItIs}, by rule {prose.ByRule}, left out {prose.Left.Count}; examples missing on a page {missing}");
return check && changed > 0 ? 1 : 0;

// ---- Reading ----------------------------------------------------------------------------------------------------------------------

// The part as shadcn writes it: from its name to the brace that ends it.
string Original(Part part)
{
    var text = File.ReadAllText($"{Snapshot}/shadcn/ui/{part.Component}.tsx");
    var from = text.IndexOf($"function {part.Name}(", StringComparison.Ordinal);
    return from < 0 ? text : text[from..(text.IndexOf("\n}\n", from, StringComparison.Ordinal) + 2)];
}

// The same without what `className` says.
static string Unclassed(string source)
{
    var bare = new StringBuilder();
    for (var at = 0; at < source.Length;)
    {
        var from = source.IndexOf("className=", at, StringComparison.Ordinal);
        if (from < 0)
        {
            return bare.Append(source, at, source.Length - at).ToString();
        }

        bare.Append(source, at, from - at);
        at = from + "className=".Length;
        if (source[at] == '"')
        {
            at = source.IndexOf('"', at + 1) + 1;
            continue;
        }

        for (var depth = 0; at < source.Length; at++)
        {
            depth += source[at] switch { '{' => 1, '}' => -1, _ => 0 };
            if (depth == 0)
            {
                at++;
                break;
            }
        }
    }

    return bare.ToString();
}

// What is written by hand in the kit.
static IEnumerable<string> KitFiles() => Directory.EnumerateFiles(Kit, "*.cs", SearchOption.AllDirectories).Select(static f => f.Replace('\\', '/'))
    .Where(static f => !f.Contains("/obj/", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal) && !f.Contains("/Generated/", StringComparison.Ordinal)).Order(StringComparer.Ordinal);

// The files a person wrote for a part: its own, and the one over a member.
string[] HandFiles(string part) => [.. KitFiles().Where(f => Path.GetFileNameWithoutExtension(f) is { } name && (name == "Ui" + part || name == "UiBound" + part || name == "Ui" + part + "Base")).Order(StringComparer.Ordinal)];

// A half written by hand goes with the original it was written beside. When shadcn changes that, a person looks at both (hand.json; `-- --seen` takes the new ones).
void CheckHands()
{
    foreach (var part in parts.Where(p => hand.Contains(p.Name)))
    {
        // Where the drawing is generated, new classes need nobody: they go into the sheet and the drawing by themselves.
        var original = drawn.Contains(part.Name) ? Unclassed(Original(part)) : Original(part);
        var now = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(original)));
        if ((string?)hands[part.Name]?["original"] == now)
        {
            continue;
        }

        if (args.Contains("--seen"))
        {
            hands[part.Name] = new JsonObject { ["original"] = now, ["why"] = (string?)hands[part.Name]?["why"] ?? "" };
            continue;
        }

        stops.Add($"shadcn changed {part.Name} (ui/{part.Component}.tsx): look at {string.Join(", ", HandFiles(part.Name))}, then run this with -- --seen.");
    }

    foreach (var gone in hands.Select(static h => h.Key).Where(name => !hand.Contains(name)).ToList())
    {
        if (args.Contains("--seen"))
        {
            hands.Remove(gone);
        }
        else
        {
            stops.Add($"hand.json says {gone}, which nobody writes by hand any more.");
        }
    }

    if (args.Contains("--seen"))
    {
        File.WriteAllText("scripts/shadcn/hand.json", new JsonObject(hands.OrderBy(static h => h.Key, StringComparer.Ordinal).Select(static h => KeyValuePair.Create(h.Key, h.Value?.DeepClone())))
            .ToJsonString(new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
    }
}

void VerifySnapshot()
{
    // recharts draws shadcn's charts, and Rask.Core draws as that version does: another one is looked at first.
    if ((string?)JsonNode.Parse(File.ReadAllText($"{Snapshot}/snapshot.json"))!["recharts"] is var pinned && File.ReadAllText("scripts/shadcn/recharts/VERSION").Trim() is var held && pinned != held)
    {
        stops.Add($"shadcn draws its charts with recharts {pinned}, and scripts/shadcn/recharts has the answers of {held}: dotnet run scripts/shadcn/recharts.cs asks the new one, scripts/shadcn/charts.cs then says what moved.");
    }

    foreach (var file in JsonNode.Parse(File.ReadAllText($"{Snapshot}/snapshot.json"))!["files"]!.AsArray())
    {
        var path = $"{Snapshot}/{(string)file!["path"]!}";
        if (!File.Exists(path) || Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) != (string)file["sha256"]!)
        {
            stops.Add($"{path} is not the file the snapshot was taken with.");
        }
    }
}

// A component's file. What hands its props to useRender draws one element, and is read as if it were written as one.
Acornima.Ast.Module ParseUi(string source)
{
    var read = Regex.Replace(source, @"(?:return|const comp =) useRender\(\{\s*defaultTagName: ""(\w+)"",\s*props: mergeProps<""\w+"">\(\s*\{\s*(?:type: render \? type : \(type \?\? ""button""\),\s*)?className: (.*?),?\s*\},\s*props\s*\),\s*render(?:: [^\n]*)?,\s*state: \{(.*?)\},?\s*\}\)", static m =>
        $"return <{m.Groups[1].Value} {string.Join(' ', m.Groups[3].Value.Split(',').Select(static p => p.Trim()).Where(static p => p.Length > 0).Select(static p => p.Contains(':', StringComparison.Ordinal) ? p.Split(':')[1].Trim() is var said && said.StartsWith('"') ? $"data-{p.Split(':')[0]}={said}" : $"data-{p.Split(':')[0]}={{{said}}}" : $"data-{p}={{{p}}}"))} className={{{m.Groups[2].Value}}} {{...props}} />", RegexOptions.Singleline);
    // `render={render ?? <Button … />}`: what it is made of.
    read = Regex.Replace(read, @"\brender=\{render \?\? (<\w+[^>]*/>)\}", "render={$1}");
    // `function ToastClose({ render = <Button />, … }) { … render={render} … }`: what it is made of, said once.
    read = Regex.Replace(read, @"\brender = (<\w+[^>]*/>),(.*?)\brender=\{render\}", static m => m.Groups[2].Value.Contains("\nfunction ", StringComparison.Ordinal) ? m.Value : $"{m.Groups[2].Value}render={{{m.Groups[1].Value}}}", RegexOptions.Singleline);
    // `<QuestionnairePrimitive.Next className={cn(buttonVariants({ size, variant }), "…")}>`: a button of the kit, which does what that piece does.
    read = Regex.Replace(read, @"<(\w+Primitive\.\w+)(\s(?:(?!>\n)[\s\S])*?className=\{cn\(\s*)buttonVariants\(\{ size, variant \}\),([\s\S]*?)</\1>", "<Button size={size} variant={variant}$2$3</Button>");
    if (read.Contains("useRender({", StringComparison.Ordinal))
    {
        stops.Add("useRender is written in a way that isn't known: " + Regex.Match(read, @"function (\w+)\((?:(?!function ).)*?useRender\(\{", RegexOptions.Singleline).Groups[1].Value);
    }

    return Parse(read);
}

// `size?: "default" | "sm"` of a function's props: the values a prop takes, which esbuild leaves out with the types.
static Dictionary<string, string[]> Unions(string source, string function) =>
    Regex.Matches(Regex.Match(source, $@"function {function}\(.*?\n(?=  (?:return|const) )", RegexOptions.Singleline).Value, @"(\w+)\?:\s*\|?\s*(""[\w-]+""(?:\s*\|\s*""[\w-]+"")+)")
        .ToDictionary(static m => m.Groups[1].Value, static m => Regex.Matches(m.Groups[2].Value, @"""([\w-]+)""").Select(static v => v.Groups[1].Value).ToArray(), StringComparer.Ordinal);

// `.cn-button { @apply … }`: the classes each look gives a name.
Dictionary<string, string[]> Rules(string css)
{
    var rules = Regex.Matches(css, @"\.cn-([\w-]+)\s*\{\s*@apply\s+([^;]*);\s*\}").ToDictionary(static m => m.Groups[1].Value, static m => Words(m.Groups[2].Value), StringComparer.Ordinal);
    foreach (Match empty in Regex.Matches(css, @"^\s*\.cn-([\w-]+)\s*\{\s*\}", RegexOptions.Multiline))
    {
        rules.TryAdd(empty.Groups[1].Value, []); // a name this look keeps for whoever writes a rule of his own
    }

    foreach (var name in Regex.Matches(css, @"^\s*\.cn-([\w-]+)[^{\n]*\{", RegexOptions.Multiline).Select(static m => m.Groups[1].Value).Where(name => !rules.ContainsKey(name)))
    {
        rules[name] = ["?"]; // more than one @apply: a stop only when a part of the kit uses it
    }

    return rules;
}

// `.cn-card-content:has(> …) { @apply … }`: what a name is only when something holds.
ILookup<string, (string When, string[] Words)> Conditions(string css) =>
    Regex.Matches(css, @"^\s*\.cn-([\w-]+)([^\w\s{-][^{\n]*?)\s*\{\s*@apply\s+([^;]*);\s*\}", RegexOptions.Multiline).ToLookup(static m => m.Groups[1].Value, static m => (m.Groups[2].Value, Words(m.Groups[3].Value)), StringComparer.Ordinal);

// 4, -3
static string? Number(Node node) => node switch { NumericLiteral { Raw: var raw } => raw, UnaryExpression { Operator: Acornima.Operator.UnaryNegation, Argument: NumericLiteral { Raw: var raw } } => "-" + raw, _ => null };

List<Part> Read(string component)
{
    var source = File.ReadAllText($"{Snapshot}/shadcn/ui/{component}.tsx");
    var program = ParseUi(source);
    var words = program.Body.SelectMany(Declarators).Where(static d => d is { Id: Identifier, Init: StringLiteral }).ToDictionary(static d => ((Identifier)d.Id).Name, static d => Text(d.Init)!, StringComparer.Ordinal);
    var imports = Regex.Matches(source, @"\b(\w+) as (\w+Primitive)\b").ToDictionary(static m => m.Groups[2].Value, static m => m.Groups[1].Value, StringComparer.Ordinal);
    var variants = new Dictionary<string, Cva>(StringComparer.Ordinal);
    foreach (var declared in program.Body.SelectMany(Declarators))
    {
        if (declared is { Id: Identifier { Name: { } name }, Init: CallExpression { Callee: Identifier { Name: "cva" } } cva })
        {
            variants[name] = ReadCva(cva);
        }
    }

    // `navigationMenuTriggerStyle`: a look with no choices, which another part is given at the call site. Its rule is the last, so that it wins over that part's own.
    var lent = variants.Where(static v => v.Value.Axes is []).ToList();

    var read = new List<Part>();
    foreach (var function in program.Body.Select(static node => node is ExportNamedDeclaration { Declaration: { } inner } ? inner : node).OfType<FunctionDeclaration>())
    {
        var part = ReadPart(component, function, variants, imports);
        foreach (var (name, said) in words)
        {
            part.Words[name] = said;
        }

        foreach (var (prop, values) in Unions(source, part.Name))
        {
            part.Takes[prop] = values;
        }

        // `VariantProps<typeof toggleVariants>`: the choices of another part, handed on.
        if (part.Axes.Count == 0 && Regex.Match(source, $@"function {part.Name}\(.*?\n(?=  (?:return|const) )", RegexOptions.Singleline) is { Value: var takes } && Regex.Match(takes, @"VariantProps<typeof (\w+)Variants>") is { Success: true } lends
            && parts.Find(p => p.Name == Pascal(lends.Groups[1].Value)) is { } lender)
        {
            part.Lent.AddRange(lender.Axes);
            foreach (var axis in lender.Axes)
            {
                part.Owners[axis.Name] = lender.Name;
            }
        }

        if (part.Root is not null)
        {
            read.Add(part);
        }
    }

    foreach (var (name, style) in lent)
    {
        read[^1].Styles[Pascal(name)] = read[^1].Add(Kebab(name), Words(style.Base), false).Class;
    }

    foreach (var alias in program.Body.SelectMany(Declarators).Where(static d => d.Init is MemberExpression))
    {
        read.Add(new Part(((Identifier)alias.Id).Name, component) { Alias = Regex.Match(source, $@"const {((Identifier)alias.Id).Name} = RechartsPrimitive\.(\w+)").Groups[1].Value }); // const Combobox = ComboboxPrimitive.Root
    }

    // const ChartStyle = ({ id, config }) => { … }: a part all the same.
    read.AddRange(program.Body.SelectMany(Declarators).Where(static d => d is { Id: Identifier { Name: [>= 'A' and <= 'Z', ..] }, Init: ArrowFunctionExpression }).Select(d => new Part(((Identifier)d.Id).Name, component)));

    return read;

    static IEnumerable<VariableDeclarator> Declarators(Node node) => node is VariableDeclaration { Declarations: var all } ? all : [];
}

Cva ReadCva(CallExpression call)
{
    if (call.Arguments is [var only])
    {
        return new Cva(Text(only)!, []);
    }

    var options = (ObjectExpression)call.Arguments[1];
    var variants = (ObjectExpression)((Property)options.Properties.First(static p => Key(p) == "variants")).Value;
    var defaults = options.Properties.FirstOrDefault(static p => Key(p) == "defaultVariants") is Property { Value: ObjectExpression set }
        ? set.Properties.ToDictionary(static p => Key(p), static p => Text(((Property)p).Value)!, StringComparer.Ordinal)
        : [];
    return new Cva(Text(call.Arguments[0])!, [.. variants.Properties.Select(p => new Axis(
        Key(p), defaults.GetValueOrDefault(Key(p)),
        [.. ((ObjectExpression)((Property)p).Value).Properties.Select(static v => (Key(v), Text(((Property)v).Value)!))]))]);
}

Part ReadPart(string component, FunctionDeclaration function, Dictionary<string, Cva> variants, Dictionary<string, string> imports)
{
    var part = new Part(function.Id!.Name, component) { Imports = imports };
    if (function.Params is [ObjectPattern { Properties: var properties }, ..])
    {
        foreach (var property in properties.OfType<Property>())
        {
            var preset = property.Value is AssignmentPattern { Right: var right } ? right : null;
            part.Defaults[Key(property)] = Text(preset);
            if (preset is BooleanLiteral { Value: var truth })
            {
                part.Truths[Key(property)] = truth;
            }
            else if (preset is not null && Number(preset) is { } number)
            {
                part.Numbers[Key(property)] = number;
            }
        }
    }

    var elements = new List<JsxElement>();
    Walk(function.Body, elements);
    // What it is under a condition: `if (collapsible === "none") { return <div>…</div> }`.
    part.Earlier.AddRange(function.Body.Body.OfType<IfStatement>().Select(static i => (Test: (Node)i.Test, Returned: i.Consequent is BlockStatement { Body: [ReturnStatement { Argument: JsxElement only }] } ? only : null)).Where(static e => e.Returned is not null).Select(static e => (e.Test, e.Returned!)));
    var main = elements.FirstOrDefault(static e => e.OpeningElement.Attributes.Any(static a => a is JsxSpreadAttribute { Argument: Identifier { Name: "props" } }));
    // `<Button render={<a {...props} />} />`: the props are the button's.
    main = elements.Find(e => Attribute(e, "render") is { } drawnWith && ReferenceEquals(drawnWith, main)) ?? main;
    part.Root = function.Body.Body.OfType<ReturnStatement>().LastOrDefault()?.Argument as JsxElement ?? elements.FirstOrDefault();
    // `<div className={cn("…", className)}>` and no `{...props}`: what takes the class stands for the part.
    main ??= part.Root is { } classed && part.Defaults.ContainsKey("className") && Attribute(classed, "className") is CallExpression { Arguments: var looksLike } && looksLike.Any(static a => a is Identifier { Name: "className" }) ? classed : null;
    if (main is not null && part.Root is { } returned)
    {
        // `const comp = <button {...props} />` put into what is returned: the part is what takes the props.
        var inside = new List<JsxElement>();
        Walk(returned, inside);
        part.Root = inside.Contains(main) ? returned : main;
    }

    // Its class has the part's name; what is drawn last is the part.
    part.Main = part.Earlier.Count > 0 && function.Body.Body.OfType<ReturnStatement>().LastOrDefault()?.Argument is JsxElement usual ? Spread(usual) : main;
    part.Root = part.Earlier.Count > 0 && part.Main is not null ? (JsxElement)function.Body.Body.OfType<ReturnStatement>().Last().Argument! : part.Root;
    // `let icon = null; if (type === "success") { icon = <CircleCheck /> }`, and `if (!icon) return null`.
    foreach (var asked in function.Body.Body.OfType<IfStatement>())
    {
        if (asked is { Consequent: BlockStatement { Body: [ExpressionStatement { Expression: AssignmentExpression { Left: Identifier { Name: var given }, Right: JsxElement drawnFor } }] }, Alternate: null })
        {
            if (!part.Given.TryGetValue(given, out var cases))
            {
                part.Given[given] = cases = [];
            }

            cases.Add((asked.Test, drawnFor));
        }
        else if (asked is { Test: UnaryExpression { Operator: Acornima.Operator.LogicalNot, Argument: Identifier { Name: var none } }, Consequent: BlockStatement { Body: [ReturnStatement { Argument: NullLiteral }] } })
        {
            part.Without = none;
        }
        else if (drawnIn.ContainsKey(part.Name))
        {
            stops.Add($"{part.Name} asks something in a way that isn't known.");
        }
    }

    foreach (var element in elements)
    {
        ReadClasses(part, element, ReferenceEquals(element, main), variants);
        if (Attribute(element, "classNames") is ObjectExpression map)
        {
            // react-day-picker's parts by name: month_caption, range_start. One rule each.
            foreach (var entry in map.Properties.OfType<Property>())
            {
                part.Add($"{Kebab(part.Name)}-{Key(entry).Replace('_', '-')}", [.. Chosen(entry.Value, part.Defaults)], false);
            }
        }
    }

    return part;

    static JsxElement? Spread(JsxElement within)
    {
        var inside = new List<JsxElement>();
        Walk(within, inside);
        return inside.Find(static e => e.OpeningElement.Attributes.Any(static a => a is JsxSpreadAttribute { Argument: Identifier { Name: "props" } }));
    }
}

void ReadClasses(Part part, JsxElement element, bool main, Dictionary<string, Cva> variants)
{
    // input-otp draws a box around its input: the part is the box.
    if ((Attribute(element, "containerClassName") ?? Attribute(element, "className")) is not { } value)
    {
        return;
    }

    var literal = new List<string>();
    var forked = new List<Node>();
    Cva? cva = null;
    IEnumerable<Node> written = value is CallExpression { Callee: Identifier { Name: "cn" }, Arguments: var given } ? given : [value];
    foreach (var argument in written)
    {
        switch (argument)
        {
            case Identifier { Name: "className" }: break;
            case var text when Text(text) is { } classes: literal.AddRange(Words(classes)); break;
            case CallExpression { Callee: Identifier { Name: var called } } when variants.TryGetValue(called, out var found): cva = found; break;
            case ConditionalExpression or LogicalExpression when forks.Contains(part.Name): forked.Add(argument); break;
            case ObjectExpression { Properties: var cases } when forks.Contains(part.Name): forked.AddRange(cases); break; // { "w-1": indicator === "line" }
            default:
                if (!hand.Contains(part.Name) && !later.Contains(part.Name))
                {
                    stops.Add($"{part.Name}: a className written as {argument.Type}.");
                }

                // cn("…", toggleVariants({ … })): another file's, whose classes are that part's.
                if (argument is CallExpression { Callee: Identifier { Name: var theirs } } && theirs.EndsWith("Variants", StringComparison.Ordinal) && drawn.Contains(part.Name)
                    && parts.Find(p => p.Name == Pascal(theirs[..^8])) is { MainRule: { } its } from)
                {
                    part.Borrowed = its.Class;
                    part.Axes.AddRange(from.Axes);
                    foreach (var axis in from.Axes)
                    {
                        part.Owners[axis.Name] = from.Name;
                    }

                    break;
                }

                part.Written.AddRange(Strings(argument));
                break;
        }
    }

    if (cva is not null)
    {
        literal.InsertRange(0, Words(cva.Base));
    }

    if (literal.Count == 0)
    {
        return;
    }

    var own = literal.FirstOrDefault(word => word.StartsWith("cn-", StringComparison.Ordinal) && !cliWords.Contains(word) && !word.EndsWith("-logical", StringComparison.Ordinal) && word != "cn-font-heading");
    var name = own?[3..] ?? (main ? Kebab(part.Name) : Text(Attribute(element, "data-slot")) ?? $"{Kebab(part.Name)}-{Kebab(Name(element).Split('.')[^1])}");
    if (own is null && !main && parts.Exists(p => p.Rules.Exists(r => r.Name == name)))
    {
        name = $"{Kebab(part.Name)}-{name}"; // `data-slot="input-group-button"` on what a combobox opens its list with: another part's name, and other classes
    }

    if (literal is ["group", "peer", ..])
    {
        name += "-frame"; // the box others look at from outside, beside the part of the same slot
    }
    else if (part.Name == "Sidebar" && Name(element) == "SheetContent")
    {
        name += "-phone";
    }

    var rule = part.Add(name, literal, main, IsSized(part, name, element, literal));
    if (rule.Words.Any(static w => !w.StartsWith("cn-rtl-", StringComparison.Ordinal)))
    {
        part.ClassOf[element] = part.Borrowed is { } borrowed ? rule.Class + " " + borrowed : rule.Class;
    }

    foreach (var fork in forked)
    {
        var (asks, yes, no) = fork switch
        {
            ConditionalExpression either => (either.Test, Text(either.Consequent)!, either.Alternate),
            Property only => (only.Value, Key(only), (Node?)null),
            _ => (((LogicalExpression)fork).Left, Text(((LogicalExpression)fork).Right)!, null),
        };
        var when = part.Add(name + "-when", Words(yes), false).Class;
        var other = no is null ? null : part.Add(name + "-else", Words(Text(no)!), false).Class;
        if (!part.Forks.TryGetValue(element, out var asked))
        {
            part.Forks[element] = asked = [];
        }

        asked.Add((asks, when, other));
    }

    if (cva is not null && main)
    {
        foreach (var axis in cva.Axes)
        {
            part.Axes.Add(axis with { Default = axis.Default ?? part.Defaults.GetValueOrDefault(axis.Name), Values = [.. axis.Values.Select(v => (v.Value, part.Add($"{name}-{axis.Name}-{v.Value}", Words(v.Classes), false).Class))] });
        }
    }
}

// `[&_svg:not([class*='size-'])]:size-4`: a button sizes the icons in it that say no size of their own, and reads that off their classes.
bool IsSized(Part part, string name, JsxElement element, List<string> words)
{
    if (Name(element) is not ("IconPlaceholder" or "svg"))
    {
        return false;
    }

    var sized = looks.Select(look => words.SelectMany(w => Expand(look, w)).Any(static w => w.Contains("size-", StringComparison.Ordinal))).Distinct().ToList();
    if (sized.Count > 1)
    {
        stops.Add($"{part.Name}: {name} has a size in one look and none in the other.");
    }

    return sized[0];
}

static IEnumerable<string> Strings(Node node) => Text(node) is { } text ? Words(text) : node.ChildNodes.Where(static c => c is not null).SelectMany(static c => Strings(c!));

// The same, one side of a condition only: the one the function's own defaults take.
static IEnumerable<string> Chosen(Node node, Dictionary<string, string?> defaults) => node switch
{
    ConditionalExpression { Test: BinaryExpression { Left: Identifier { Name: var name }, Right: var right }, Consequent: var yes, Alternate: var no } =>
        Chosen(defaults.GetValueOrDefault(name) == Text(right) ? yes : no, defaults),
    ConditionalExpression { Alternate: var no } => Chosen(no, defaults),
    _ => Text(node) is { } text ? Words(text) : node.ChildNodes.Where(static c => c is not null).SelectMany(c => Chosen(c!, defaults)),
};

// ---- The yardstick ----------------------------------------------------------------------------------------------------------------

// Each function's classes, as this reading writes them out, are the ones shadcn's site serves for that look.
void CrossCheck()
{
    foreach (var look in looks)
    {
        foreach (var component in components)
        {
            var json = JsonNode.Parse(File.ReadAllText($"{Snapshot}/shadcn/published/{look}/{component}.json"))!;
            var served = Functions(ParseUi((string)json["files"]![0]!["content"]!), static w => w);
            var ours = Functions(ParseUi(File.ReadAllText($"{Snapshot}/shadcn/ui/{component}.tsx")), words => words.SelectMany(w => Expand(look, w)));
            foreach (var (name, classes) in ours)
            {
                var other = served.GetValueOrDefault(name) ?? [];
                string[] extra = [.. classes.Except(other).Order(StringComparer.Ordinal)], missing = [.. other.Except(classes).Order(StringComparer.Ordinal)];
                // shadcn's own tool writes a rule with a condition out as if it always held. The kit keeps the condition.
                missing = [.. missing.Except(within[look].SelectMany(static c => c).SelectMany(static c => c.Words))];
                if (missing.Length > 0)
                {
                    stops.Add($"not what the site serves, {look} {name}: ours only [{string.Join(' ', extra)}] theirs only [{string.Join(' ', missing)}]");
                }

                merged.UnionWith(extra.Select(word => (look, name, word)));
            }
        }
    }

    static Dictionary<string, HashSet<string>> Functions(Acornima.Ast.Module program, Func<IEnumerable<string>, IEnumerable<string>> expand)
    {
        var found = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var node in program.Body)
        {
            var inner = node is ExportNamedDeclaration { Declaration: { } declared } ? declared : node;
            if (inner is FunctionDeclaration { Id.Name: var name } function)
            {
                var elements = new List<JsxElement>();
                Walk(function.Body, elements);
                found[name] = [.. expand(elements.Select(static e => Attribute(e, "className")).Where(static c => c is not null).SelectMany(static c => Strings(c!)))];
            }
            else if (inner is VariableDeclaration { Declarations: [{ Id: Identifier { Name: { } variable }, Init: CallExpression { Callee: Identifier { Name: "cva" } } cva }] })
            {
                found[variable] = [.. expand(Strings(cva.Arguments[0]).Concat((cva.Arguments is [_, ObjectExpression { Properties: var said }] ? said.AsEnumerable() : []).Where(static p => Key(p) == "variants").SelectMany(static p => Strings(((Property)p).Value))))];
            }
        }

        return found;
    }
}

IEnumerable<string> Expand(string look, string word)
{
    if (!word.StartsWith("cn-", StringComparison.Ordinal) || word is "cn-font-heading" || cliWords.Contains(word))
    {
        return [word];
    }

    if (!styles[look].TryGetValue(word[3..], out var classes))
    {
        return []; // a name this look says nothing about
    }

    if (classes is ["?"])
    {
        stops.Add($"{look}: .{word} is more than one @apply.");
    }

    return classes;
}

// ---- CSS --------------------------------------------------------------------------------------------------------------------------

void WriteCss()
{
    var theme = JsonNode.Parse(File.ReadAllText($"{Snapshot}/shadcn/neutral.json"))!["cssVarsV4"]!;
    var css = new StringBuilder(Notice("/*", " */"));
    css.Append(File.ReadAllText($"{Snapshot}/tw-animate-css/dist/tw-animate.css").Trim()).Append("\n\n");
    css.Append(Twins(File.ReadAllText($"{Snapshot}/shadcn/tailwind.css").Trim())).Append("\n\n@custom-variant dark (&:is(.dark *));\n\n@theme inline {\n");
    foreach (var (step, by) in new[] { ("sm", "0.6"), ("md", "0.8"), ("lg", "1"), ("xl", "1.4"), ("2xl", "1.8"), ("3xl", "2.2"), ("4xl", "2.6") })
    {
        css.Append(CultureInfo.InvariantCulture, $"  --radius-{step}: calc(var(--radius) * {by});\n");
    }

    foreach (var (name, _) in theme["light"]!.AsObject().Where(static v => v.Key != "radius"))
    {
        css.Append(CultureInfo.InvariantCulture, $"  --color-{name}: var(--{name});\n");
    }

    css.Append("  --font-heading: var(--font-sans);\n}\n\n@layer theme {\n");
    foreach (var (selector, values) in new[] { (":root", "light"), (".dark", "dark") })
    {
        css.Append(CultureInfo.InvariantCulture, $"  {selector} {{\n");
        foreach (var (name, value) in theme[values]!.AsObject())
        {
            css.Append(CultureInfo.InvariantCulture, $"    --{name}: {(string)value!};\n");
        }

        css.Append("  }\n");
    }

    css.Append("}\n\n@layer base {\n  * {\n    @apply border-border outline-ring/50;\n  }\n  body {\n    @apply bg-background text-foreground;\n  }\n}\n");
    output[$"{Kit}/Styles/generated/theme.css"] = css.ToString();

    foreach (var look in looks)
    {
        var plain = new StringBuilder();
        var light = new StringBuilder();
        var states = new StringBuilder();
        var said = new StringBuilder();
        var last = "";
        foreach (var (part, rule, varies) in parts.SelectMany(static p => p.Rules.Select(r => (p.Name, r, p.Axes.Count > 0))))
        {
            if (part != last)
            {
                states.Append(said);
                said.Clear();
                last = part;
            }

            // One rule for one part: Tailwind then orders its classes as it orders them in shadcn's markup.
            var words = rule.Words.SelectMany(w => Expand(look, w)).Select(static w => w == "cn-font-heading" ? "font-heading" : w)
                .Where(w => !cliWords.Contains(w) && !IsMark(w) && !merged.Contains((look, part, w)) && !IsNoClass(w))
                // `text-[0.8rem]` stands in for a `text-sm` of the part's base, line height and all: in CSS the base's would stay.
                .SelectMany(static w => w.StartsWith("text-[", StringComparison.Ordinal) ? [w, "leading-[inherit]"] : new[] { w }).ToList();
            words = [.. words.Select(w => InOurWords(part, w))];
            Rule(plain, rule.Name, words.Where(static w => !IsState(w)), always: true);
            foreach (var (when, held) in within[look][rule.Name])
            {
                states.Append(CultureInfo.InvariantCulture, $"  :where(.ui-{rule.Name}):not(ui ui){when} {{\n    @apply {string.Join(' ', held)};\n  }}\n");
            }

            Rule(light, rule.Name, words.Where(w => IsState(w) && !Weighs(w)).Select(OwnTwin), weighs: false);
            words = [.. words.Where(w => !IsState(w) || Weighs(w)).Select(OwnTwin)];

            // A variant's `focus-visible:` may not come after the base's `aria-invalid:`, as it doesn't in Tailwind's own order.
            Rule(states, rule.Name, words.Where(w => IsState(w) && (!varies || IsPointed(w))));
            Rule(said, rule.Name, words.Where(w => IsState(w) && varies && !IsPointed(w)));
        }

        states.Append(said);

        output[$"{Kit}/Styles/generated/{look}.css"] = Notice("/*", " */")
            + "/*\n  A class at the call site against a part's own, as tailwind-merge and Tailwind's order settle it for shadcn. What always holds is below the\n"
            + "  utilities: Ui.Button.Class(\"w-full\") wins. What holds in a state is among them, after a plain class and before one of the same state:\n"
            + "  hover:bg-muted at the call site wins over the button's own hover, bg-muted does not. A state weighs as much as its own selector does,\n"
            + "  and one that weighs nothing (`sm:`, `data-open:`) as much as a plain class: the names with own- are the part's side of it (theme.css).\n*/\n"
            + "@layer components {\n  @layer ui-look {\n    /* A row of a long list, of which only those in sight are drawn. */\n    :root {\n      --list-row-height: " + RowOf(look) + ";\n    }\n" + plain + "  }\n}\n\n@layer utilities {\n" + light + states + "}\n";
    }

    void Rule(StringBuilder into, string name, IEnumerable<string> words, bool always = false, bool weighs = true)
    {
        var list = string.Join(' ', words.Distinct());
        if (list.Length > 0)
        {
            var selector = $".ui-{name}{(stands.TryGetValue(name, out var also) ? ", " + also : "")}";
            into.Append(always ? $"    {selector} {{\n      @apply {list};\n    }}\n" : $"  {(weighs ? $":where({selector}):not(ui ui)" : selector)} {{\n    @apply {list};\n  }}\n");
        }
    }
}

// How tall a row of a list is: a line of its text and the room over and under it. A list of a select and of a combobox have the same.
string RowOf(string look)
{
    var heights = new[] { "combobox-item", "select-item" }.Select(item => (Text: styles[look][item].Contains("text-sm"), Room: styles[look][item].Select(static w => Regex.Match(w, @"^py-([\d.]+)$")).FirstOrDefault(static m => m.Success)?.Groups[1].Value)).Distinct().ToList();
    if (heights is [(true, { } room)])
    {
        return $"calc(1.25rem + 2 * {room} * var(--spacing))";
    }

    stops.Add($"{look}: the rows of a list are not a line of small text and the room around it, or not the same in a select and a combobox.");
    return "";
}

// A screen's width and shadcn's own states add nothing to a selector's weight, so nothing would tell a class at the call site for the same state from
// a plain one. Each is told apart by the least there is, a tag no page has; and has a twin without it for the parts' own rules.
string Twins(string css)
{
    var both = Regex.Replace(css, @"@custom-variant ([\w-]+) \{\n(.*?)\n\}", static m =>
        $"@custom-variant own-{m.Groups[1].Value} {{\n{m.Groups[2].Value}\n}}\n\n@custom-variant {m.Groups[1].Value} {{\n{Regex.Replace(m.Groups[2].Value, @"(?<=\))(?=,$| \{$)", ":not(ui)", RegexOptions.Multiline)}\n}}", RegexOptions.Singleline);
    foreach (var width in widths)
    {
        both += $"\n\n@custom-variant own-{width} {{\n  @media (width >= theme(--breakpoint-{width})) {{\n    @slot;\n  }}\n}}\n\n@custom-variant {width} {{\n  @media (width >= theme(--breakpoint-{width})) {{\n    &:not(ui) {{\n      @slot;\n    }}\n  }}\n}}";
    }

    return both;
}

// `group-data-horizontal/tabs`: the state at the bottom of it.
static (string Before, string State, string After) Bottom(string variant)
{
    var m = Regex.Match(variant, @"^((?:(?:group|peer|has|not)-)*)(.*?)((?:/[\w-]+)?)$");
    return (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);
}

static string[] Variants(string word)
{
    var (found, depth, from) = (new List<string>(), 0, 0);
    for (var at = 0; at < word.Length; at++)
    {
        depth += word[at] is '[' or '(' ? 1 : word[at] is ']' or ')' ? -1 : 0;
        if (word[at] == ':' && depth == 0)
        {
            found.Add(word[from..at]);
            from = at + 1;
        }
    }

    return [.. found];
}

string OwnTwin(string word) => Variants(word).Reverse().Aggregate(word[(Variants(word).Sum(static v => v.Length + 1))..], (rest, variant) =>
    Bottom(variant) is var (before, state, after) && twins.Contains(state) ? $"{before}own-{state}{after}:{rest}" : $"{variant}:{rest}");

// Words of shadcn's Tailwind makes no rule of, in shadcn's own apps either: a width it has not, a state written without its brackets, a word it doesn't
// know. In a class list they are passed over; in an @apply they would stop the build, which names any that is not here.
static bool IsNoClass(string word) => word.StartsWith("xs:", StringComparison.Ordinal) || Regex.IsMatch(word, @"(^|:)data-[\w-]+=") || word.Contains(":easing-[", StringComparison.Ordinal);

// Whether a word's states make its selector heavier than a plain class's.
bool Weighs(string word) => Variants(word).Any(variant =>
{
    var state = Bottom(variant).State;
    if (twins.Contains(state) || state is "*" or "**" or "ltr" or "rtl" or "before" or "after" or "placeholder" or "file" or "selection" or "marker" || state is "motion-reduce" or "motion-safe" || state.StartsWith("in-", StringComparison.Ordinal) || state.StartsWith("supports-", StringComparison.Ordinal) || state.StartsWith('@'))
    {
        return false;
    }

    if (state.StartsWith('['))
    {
        return Regex.IsMatch(state[1..^1], @"[.\[#]|(?<!:):(?!:)");
    }

    if (!Regex.IsMatch(state, @"^(data|aria)-|^nth-|^(hover|active|focus|focus-visible|focus-within|disabled|dark|first|last|only|odd|even|empty|checked|invalid|required|read-only|open)$"))
    {
        stops.Add($"`{word}`: how much `{state}` weighs is not known; give it a line in Weighs.");
    }

    return true;
});

// The state a class waits for, by the name Core or the browser gives it.
string InOurWords(string part, string word) => (says.GetValueOrDefault(part) ?? []).Aggregate(word, (w, s) =>
{
    if (w.Contains(s.From, StringComparison.Ordinal))
    {
        used.Add($"says {part} {s.From}");
    }

    return w.Replace(s.From, s.To, StringComparison.Ordinal);
});

// A line nothing asks for any more: what it was for is gone, or goes by another name, and what was decided about it is not said of the new one.
void Unused()
{
    // With the part it is drawn with: a menu beside a row is a menu, and takes what one takes.
    string Drawn(Part part) => Original(part) + (part.Root is { } root && byName.TryGetValue(Name(root), out var under) && under != part ? Drawn(under) : "");
    var lines = says.SelectMany(static s => s.Value.Select(one => $"says {s.Key} {one.From}")).Concat(spoken.Keys.Select(static words => "spoken " + words));
    stops.AddRange(lines.Where(line => !used.Contains(line)).Select(static line => $"nothing asks for the line `{line}` any more."));
    stops.AddRange(leftOut.Where(l => byName.TryGetValue(l.Key, out _)).SelectMany(l => l.Value.Where(prop => !Regex.IsMatch(Drawn(byName[l.Key]), $@"\b{prop}\b")).Select(prop => $"{l.Key} has no {prop} any more: take it out of leftOut.")));
    stops.AddRange(leftOut.Keys.Concat(standsOn.Keys).Concat(drawnIn.Keys).Concat(asks.Keys).Concat(says.Keys).Concat(controls).Concat(open).Concat(forks).Concat(links).Concat(drawn).Where(name => !byName.ContainsKey(name)).Distinct().Select(static name => $"{name} has a line in a table and is no longer a part of shadcn's."));
    stops.AddRange(stands.Keys.Where(name => !parts.Exists(p => p.Rules.Exists(r => r.Name == name))).Select(static name => $"stands: shadcn has no {name} any more."));
}

// `group/button`, `peer`: names other classes look for, no style of their own. They stay in the markup.
static bool IsMark(string word) => word is "group" or "peer" || word.StartsWith("group/", StringComparison.Ordinal) || word.StartsWith("peer/", StringComparison.Ordinal);

// Has a variant: a colon outside brackets.
static bool IsState(string word)
{
    var depth = 0;
    foreach (var letter in word)
    {
        depth += letter is '[' or '(' ? 1 : letter is ']' or ')' ? -1 : 0;
        if (letter == ':' && depth == 0)
        {
            return true;
        }
    }

    return false;
}

// Only the pointer and the keyboard: Tailwind puts them before aria-*, data-*, dark and the rest.
static bool IsPointed(string word) => Variants(word).All(static v => v is "hover" or "focus" or "focus-visible" or "focus-within" or "active");

static string Notice(string open, string close) =>
    $"{open} <auto-generated/> by scripts/shadcn/generate.cs from shadcn/ui (MIT, Copyright (c) 2023 shadcn); see src/Rask.Ui/NOTICES.txt.{close}\n";

// ---- C# ---------------------------------------------------------------------------------------------------------------------------

void WriteParts()
{
    foreach (var component in parts.GroupBy(static p => p.Component))
    {
        var enums = new StringBuilder();
        var types = new StringBuilder();
        foreach (var part in component.Where(p => !known.Contains(p.Name) && !nothing.Contains(p.Name)))
        {
            if (part.Alias is { Length: > 0 } theirs)
            {
                // const ChartTooltip = RechartsPrimitive.Tooltip
                types.Append(CultureInfo.InvariantCulture, $"\n/// <summary>shadcn's <c>{part.Name}</c>, which is recharts' own: {aliases.GetValueOrDefault(part.Name)}</summary>\npublic sealed partial class Ui{part.Name} : Chart{theirs}Base;\n");
                continue;
            }

            WritePart(part, types, enums);
        }

        foreach (var part in component.Where(p => hand.Contains(p.Name)))
        {
            Enums(part, enums);
            if (drawn.Contains(part.Name))
            {
                try
                {
                    types.Append(new Drawing(part, drawings).Write());
                }
                catch (NotSupportedException why)
                {
                    stops.Add($"{part.Name} can't be drawn: it {why.Message}.");
                }
            }
        }

        // Numbers and words the file keeps for itself, for the half by hand: SIDEBAR_WIDTH_MOBILE.
        if (component.First().Words is { Count: > 0 } words && component.Any(p => hand.Contains(p.Name)))
        {
            types.Append(CultureInfo.InvariantCulture, $"\n/// <summary>What shadcn's file keeps for itself.</summary>\ninternal static class {Pascal(component.Key)}Words\n{{\n")
                .Append(string.Join("\n", words.Select(static w => $"    internal const string {string.Concat(w.Key.Split('_').Select(static one => one[..1] + one[1..].ToLowerInvariant()))} = {Said(w.Value)};\n"))).Append("}\n");
        }

        foreach (var (name, look) in component.SelectMany(static p => p.Styles))
        {
            enums.Append(enums.Length == 0 ? "" : "\n").Append(CultureInfo.InvariantCulture, $"    /// <summary>shadcn's <c>{char.ToLowerInvariant(name[0])}{name[1..]}()</c>, for another part to look so: <c>.Class(Ui.{name})</c>.</summary>\n    public const string {name} = \"{look}\";\n");
        }

        if (types.Length + enums.Length == 0)
        {
            continue;
        }

        output[$"{Kit}/Generated/{Pascal(component.Key)}.g.cs"] = Notice("//", "") + "#nullable enable\nnamespace Rask;\n"
            + (enums.Length == 0 ? "" : "\npublic static partial class Ui\n{\n" + enums.ToString().TrimEnd('\n') + "\n}\n") + types;
    }
}

// The choices of a variant, `default` left out: a part with no step taken is shadcn's default.
void Enums(Part part, StringBuilder enums)
{
    // What it is made of has choices of its own, by its own name.
    foreach (var axis in part.Choices().Where(a => !part.Owners.ContainsKey(a.Name) && !(drawn.Contains(part.Name) && part.Root is not null && open.Contains(Name(part.Root)))))
    {
        enums.Append(enums.Length == 0 ? "" : "\n").Append(CultureInfo.InvariantCulture,
            $"    /// <summary>shadcn's <c>{axis.Name}</c> of <c>{part.Name}</c>. {(axis.Default is null ? "Unset, nothing is said." : $"Unset, it is <c>{axis.Default}</c>.")}</summary>\n    public enum {part.Name}{Pascal(axis.Name)}\n    {{\n");
        // A part made of this one may be drawn another way by itself, and then `default` has to be said.
        foreach (var (value, _) in axis.Values.Where(v => v.Value != axis.Default || (open.Contains(part.Name) && axis.Name == "variant")))
        {
            enums.Append(CultureInfo.InvariantCulture, $"        /// <summary><c>{value}</c></summary>\n        {Pascal(value)},\n");
        }

        enums.Append("    }\n");
    }
}

void WritePart(Part part, StringBuilder types, StringBuilder enums)
{
    var root = part.Main ?? part.Root;
    if (root is null || !ReferenceEquals(part.Main, part.Root))
    {
        stops.Add($"{part.Name} is more than one element, or holds none: give it a line in Hand.");
        return;
    }

    var element = Name(root);
    var under = byName.GetValueOrDefault(element);
    string tag;
    string? role = Text(Attribute(root, "role"));
    if (under is not null)
    {
        (tag, var inherited) = TagOf(under);
        role ??= inherited;
    }
    else if (char.IsLower(element[0]))
    {
        tag = element;
    }
    else if (element == "IconPlaceholder")
    {
        tag = "svg";
    }
    else if (tags.TryGetValue(element, out var mapped))
    {
        tag = mapped.Tag;
        role ??= mapped.Role;
    }
    else
    {
        stops.Add($"{part.Name} draws {element}, which has no line in Tags or Hand.");
        return;
    }

    Enums(part, enums);
    var isIcon = element == "IconPlaceholder";
    var isLink = links.Contains(part.Name);
    var body = new StringBuilder();
    foreach (var axis in part.Choices())
    {
        body.Append(CultureInfo.InvariantCulture, $"    /// <summary>shadcn's <c>{axis.Name}</c>{(axis.Default is null ? "" : $"; <c>{axis.Default}</c> when unset")}.</summary>\n    public Ui.{part.Name}{Pascal(axis.Name)}? {Pascal(axis.Name)} {{ get; set; }}\n\n");
    }

    if (open.Contains(part.Name))
    {
        foreach (var axis in part.Axes)
        {
body.Append(CultureInfo.InvariantCulture, $"    /// <summary>What it is, for a part made of it: that one's own preset where the call site doesn't say.</summary>\n    private protected virtual Ui.{part.Name}{Pascal(axis.Name)}? {Pascal(axis.Name)}Drawn => {Pascal(axis.Name)};\n\n");
        }
    }

    if (part.Defaults.ContainsKey("inset"))
    {
        body.Append("    /// <summary>Whether it is indented, in line with rows that have an icon.</summary>\n    public bool? Inset { get; set; }\n\n    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)\n    {\n        if (Inset == true)\n        {\n            data[\"inset\"] = \"true\";\n        }\n    }\n\n");
    }

    if (isIcon)
    {
        body.Append(CultureInfo.InvariantCulture, $"    private protected override string Drawing => {IconDrawing(Text(Attribute(root, "lucide"))!)};\n\n");
    }
    else
    {
        body.Append(CultureInfo.InvariantCulture, $"    {(isLink ? "private protected override string PlainTag" : "/// <inheritdoc />\n    protected override string? TagName")} => \"{tag}\";\n\n");
    }

    var constants = root.OpeningElement.Attributes.OfType<JsxAttribute>().Select(static a => (Name: ((JsxIdentifier)a.Name).Name, Value: Text(a.Value is JsxExpressionContainer { Expression: var e } ? e : a.Value))).Where(static a => a.Value is not null).ToList();
    if (constants.Find(static c => c.Name == "data-slot").Value is { } slot)
    {
        body.Append(CultureInfo.InvariantCulture, $"    private protected override string Slot => \"{slot}\";\n");
    }

    if (role is not null)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override string? PartRole => \"{role}\";\n");
    }

    var names = constants.Where(static c => c.Name.StartsWith("aria-", StringComparison.Ordinal)).Select(c => $"(\"{c.Name[5..]}\", {Spoken(c.Value!)})").ToList();
    if (names.Count > 0)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override (string Name, string? Value)[] Names => [{string.Join(", ", names)}];\n");
    }

    // data-*: a constant, a variant's value, and the orientation Base UI writes and shadcn's classes read.
    var marks = constants.Where(static c => c.Name.StartsWith("data-", StringComparison.Ordinal) && c.Name != "data-slot").Select(static c => $"(\"{c.Name[5..]}\", \"{c.Value}\")").ToList();
    if (element is "Separator" && constants.Find(static c => c.Name == "orientation").Value is { } fixedWay)
    {
        marks.Add($"(\"orientation\", \"{fixedWay}\")");
    }

    var varying = root.OpeningElement.Attributes.OfType<JsxAttribute>()
        .Select(static a => (Name: ((JsxIdentifier)a.Name).Name, Value: (a.Value as JsxExpressionContainer)?.Expression))
        .Where(static a => a.Name.StartsWith("data-", StringComparison.Ordinal) && a.Value is Identifier)
        .Select(a => (Mark: a.Name[5..], Prop: ((Identifier)a.Value!).Name)).ToList();
    if (element is "SeparatorPrimitive" or "Separator" && part.Defaults.ContainsKey("orientation"))
    {
        varying.Add(("orientation", "orientation"));
    }

    foreach (var (mark, prop) in varying)
    {
        if (part.Choices().FirstOrDefault(c => c.Name == prop) is { } axis)
        {
            marks.Add($"(\"{mark}\", {Switch(axis, static v => v)})");
        }
        else if (prop != "inset")
        {
            stops.Add($"{part.Name}: data-{mark} is {prop}, which is no variant.");
        }
    }

    marks.AddRange((asks.GetValueOrDefault(part.Name) ?? []).Select(static ask => $"(\"{ask}\", \"\")"));
    if (marks.Count > 0)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override (string Name, string? Value)[] Marks => [{string.Join(", ", marks)}];\n");
    }

    if (Inner(part, root) is { } inner)
    {
        body.Append(CultureInfo.InvariantCulture, $"\n    internal override Component?[]? ChildrenArray => null;\n\n    /// <inheritdoc />\n    protected override IEnumerable<Component?> RenderChildren() => {inner};\n");
    }

    var classes = string.Join(' ', new[] { under is null ? null : ClassOf(under), part.MainRule?.Class }.Where(static c => c is not null));
    if (classes.Length > 0 || part.Axes.Count > 0)
    {
        var pieces = part.Axes.Select(axis => Switch(axis, value => axis.Values.First(v => v.Value == value).Classes));
        body.Append(CultureInfo.InvariantCulture, $"\n    private protected override string? Look => {string.Join(" + \" \" + ", pieces.Select(static p => $"({p})").Prepend($"\"{classes}\""))};\n");
    }

    // A half by hand may say what it is for.
    var summary = drawings.Hand.Speaks("Ui" + part.Name) ? "" : $"/// <summary>shadcn's <c>{part.Name}</c>: a <c>&lt;{tag}&gt;</c>.</summary>\n";
    var isOpen = open.Contains(part.Name);
    types.Append(CultureInfo.InvariantCulture, $"\n{(isOpen && summary.Length == 0 ? $"/// <summary>What a <c>{part.Name}</c> and the parts that are one share.</summary>\n" : summary)}public {(isOpen ? "abstract" : "sealed")} partial class Ui{part.Name}{(isOpen ? "Base" : "")} : {(isIcon ? "UiDrawing" : isLink ? presses.Contains(part.Name) ? "UiPressPart" : "UiLinkPart" : "UiPart")}\n{{\n{body}}}\n")
        .Append(isOpen ? $"\n{(summary.Length == 0 ? "" : "/// <inheritdoc />\n")}public sealed partial class Ui{part.Name} : Ui{part.Name}Base;\n" : "");

    string Switch(Axis axis, Func<string, string> of) =>
        $"{(open.Contains(part.Name) ? $"{Pascal(axis.Name)}Drawn" : Pascal(axis.Name))} switch {{ {string.Join(", ", axis.Values.Where(v => v.Value != axis.Default).Select(v => $"Ui.{part.Name}{Pascal(axis.Name)}.{Pascal(v.Value)} => \"{of(v.Value)}\""))}, _ => {(axis.Default is null ? "null" : $"\"{of(axis.Default)}\"")} }}";
}

// What a part draws beside what is written in it: `{children ?? <Chevron />}`, or an icon after them. Null where it is only them.
string? Inner(Part part, JsxElement root)
{
    var children = root.Children.Where(static c => c is not JsxText { Value: var space } || !string.IsNullOrWhiteSpace(space)).ToList();
    if (children is [] || children is [JsxExpressionContainer { Expression: Identifier { Name: "children" } }])
    {
        return null;
    }

    if (children is [JsxExpressionContainer { Expression: LogicalExpression { Left: Identifier { Name: "children" }, Right: JsxElement own } }])
    {
        return $"Children is null ? [{Fixed(part, own)}] : base.RenderChildren()";
    }

    return "[" + string.Join(", ", children.Select(child => child switch
    {
        JsxExpressionContainer { Expression: Identifier { Name: "children" } } => ".. base.RenderChildren()",
        JsxElement drawn => Fixed(part, drawn),
        JsxText { Value: var said } => Spoken(said.Trim()),
        _ => throw new NotSupportedException($"{part.Name} holds {child.Type}"),
    })) + "]";
}

string Fixed(Part part, JsxElement drawn)
{
    var name = Name(drawn);
    var start = name == "IconPlaceholder" ? "Lucide." + IconName(Text(Attribute(drawn, "lucide"))!) : "Markup." + Pascal(name);
    var slot = Text(Attribute(drawn, "data-slot"));
    var inside = Inner(part, drawn);
    return start + (part.ClassOf.TryGetValue(drawn, out var look) ? $".Class(\"{look}\")" : "") + (slot is null ? "" : $".Data(\"slot\", \"{slot}\")") + inside;
}

string Spoken(string words)
{
    if (spoken.TryGetValue(words, out var key))
    {
        used.Add("spoken " + words);
        return $"RaskStrings.Get(RaskString.{key}, \"{words}\")";
    }

    // `bottom`, `true`, `button`: a value, no word a reader meets.
    if (Regex.IsMatch(words, "[A-Z ]"))
    {
        stops.Add($"\"{words}\" is said to the reader and has no RaskString: give it a line in spoken.");
    }

    return $"\"{words}\"";
}

// lucide-react's name is the C# one; where lucide-static files it under another, that one.
string IconName(string name)
{
    var bare = name == "Icon" ? "Package" : name.EndsWith("Icon", StringComparison.Ordinal) ? name[..^4] : name.StartsWith("Icon", StringComparison.Ordinal) ? name[4..] : name;
    var file = iconAliases.GetValueOrDefault(bare) ?? Regex.Replace(bare, "(?<=[a-z0-9])(?=[A-Z])|(?<=[a-zA-Z])(?=[0-9])|(?<=[A-Z])(?=[A-Z][a-z])", "-").ToLowerInvariant();
    return icons.ContainsKey(file) ? Pascal(file) : throw new NotSupportedException($"has no icon {name}");
}

bool HasIcon(string name) => icons.ContainsKey(iconAliases.GetValueOrDefault(name) ?? Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant());

string IconDrawing(string name) => "\"\"\"" + icons.First(icon => Pascal(icon.Key) == IconName(name)).Value + "\"\"\"";

(string Tag, string? Role) TagOf(Part part)
{
    var element = Name(part.Main!);
    return char.IsLower(element[0]) ? (element, null) : tags.TryGetValue(element, out var mapped) ? mapped : ("div", null);
}

static string? ClassOf(Part part) => part.MainRule?.Class;

// Every class name the parts written by hand draw with.
void WriteLook()
{
    var look = new StringBuilder(Notice("//", "") + "#nullable enable\nnamespace Rask;\n\n/// <summary>The class each part of shadcn's is drawn with, by its name.</summary>\ninternal static class UiLook\n{\n");
    foreach (var rule in parts.Where(p => known.Contains(p.Name) || p.Name is "Button" or "InputGroup" or "InputGroupAddon").SelectMany(static p => p.Rules).DistinctBy(static r => r.Name))
    {
        look.Append(CultureInfo.InvariantCulture, $"    internal const string {Pascal(rule.Name)} = \"{rule.Class}\";\n");
    }

    output[$"{Kit}/Generated/UiLook.g.cs"] = look.Append("}\n").ToString();
}

void WriteIcons()
{
    var source = new StringBuilder("// <auto-generated/> by scripts/shadcn/generate.cs from lucide-static (ISC); see src/Rask.Ui/NOTICES.txt.\n#nullable enable\nnamespace Rask;\n\n/// <summary>Lucide's icons, drawn where they stand: <c>Ui.Button[Lucide.Plus, \"New\"]</c>.</summary>\npublic static partial class Lucide\n{\n");
    // Two of Lucide's names may be one in C# (an old name beside the new): the same drawing, once.
    foreach (var (name, drawing) in icons.DistinctBy(static icon => Pascal(icon.Key), StringComparer.OrdinalIgnoreCase))
    {
        source.Append(CultureInfo.InvariantCulture, $"    /// <summary><c>{name}</c></summary>\n    public static LucideIcon {Pascal(name)} => LucideIcon.Of(\"{name}\", \"\"\"{drawing}\"\"\");\n\n");
    }

    output[$"{Kit}/Generated/Lucide.g.cs"] = source.ToString().TrimEnd('\n') + "\n}\n";
}

// ---- Examples and pages -------------------------------------------------------------------------------------------------------------

// Every example shadcn's pages show, as a component: translated, or written by hand over the original it was written from (written.json).
(HashSet<string> Written, List<string> Skipped) WriteExamples()
{
    var written = new HashSet<string>(StringComparer.Ordinal);
    var skipped = new List<string>();
    var source = new StringBuilder(Notice("//", "") + "#nullable enable\nusing System.Globalization;\nusing System.Text;\nusing System.Text.RegularExpressions;\nusing Rask.Values;\nusing Rask.Wire;\n\nnamespace Rask.Site.Kit;\n");
    var shown = documented.SelectMany(static c => Regex.Matches(File.ReadAllText($"{Snapshot}/shadcn/docs/{c}.mdx"), @"<ComponentPreview\b[^>]*?\bname=""([\w-]+)""").Select(static m => m.Groups[1].Value)).Where(static n => !n.EndsWith("-rtl", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
    var byHand = JsonNode.Parse(File.ReadAllText("scripts/shadcn/written.json"))!.AsObject().Where(static w => w.Value!["shows"] is null).ToDictionary(static w => w.Key, static w => w.Value!, StringComparer.Ordinal);
    var charts = Directory.EnumerateFiles($"{Snapshot}/shadcn/charts", "*.tsx").Select(static f => Path.GetFileNameWithoutExtension(f)).Where(name => !shown.Contains(name)).ToHashSet(StringComparer.Ordinal);
    foreach (var name in shown.Concat(charts).Order(StringComparer.Ordinal))
    {
        var file = $"{Snapshot}/shadcn/{(charts.Contains(name) ? "charts" : "examples")}/{name}.tsx";
        try
        {
            var example = new ExampleTranslator(tables).Translate(File.ReadAllText(file));
            written.Add(name);
            source.Append(CultureInfo.InvariantCulture, $"\npublic sealed partial class {Pascal(name)}Example : Component\n{{\n    {Indented(example.Class, 4)}\n}}\n");
            continue;
        }
        catch (NotSupportedException why)
        {
            if (!byHand.Remove(name, out var line))
            {
                stops.Add($"{file}{(why is Unread { Line: var read } ? $"({read})" : "")}: the example {name} {why.Message}: teach examples.cs, or give it a line in written.json that says why not.");
                continue;
            }

            skipped.Add($"{name} ({(line["missing"] is null ? "by hand" : "missing")}: {(string)line["why"]!})");
            if (Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) != (string)line["original"]!)
            {
                stops.Add($"shadcn changed {name}: look at {Site}/Examples/{Pascal(name)}Example.cs, then give written.json the new hash.");
            }

            if (line["missing"] is null)
            {
                written.Add(name);
            }
        }
    }

    stops.AddRange(byHand.Keys.Select(static gone => $"written.json has a line for {gone}, which no page shows any more or examples.cs translates."));
    source.Append("\n/// <summary>The examples by the names shadcn gives them.</summary>\npublic sealed partial class KitExampleOf : Component\n{\n    public required string Name { get; set; }\n\n    protected override Component? Render() => Name switch\n    {\n");
    foreach (var name in written.Order(StringComparer.Ordinal))
    {
        source.Append(CultureInfo.InvariantCulture, $"        \"{name}\" => {Pascal(name)}Example,\n");
    }

    output[$"{Site}/Generated/Examples.g.cs"] = source.Append("        _ => null,\n    };\n}\n").ToString();
    return (written, skipped);
}

// shadcn's blocks (snapshot/shadcn/blocks): a page and the components beside it, each compiled under the block's name, Login01LoginForm, for ten have a
// LoginForm and a project has room for one. What a reader copies is the same with the plain names.
int WriteBlocks()
{
    var source = new StringBuilder(Notice("//", "") + "#nullable enable\nusing System.Globalization;\n\nnamespace Rask.Site.Kit;\n");
    var list = new StringBuilder();
    var draws = new StringBuilder();
    var written = 0;
    foreach (var about in JsonNode.Parse(File.ReadAllText($"{Snapshot}/shadcn/blocks/blocks.json"))!.AsArray().Where(static b => b!["description"] is not null))
    {
        var (block, says, kind) = ((string)about!["name"]!, (string)about["description"]!, (string)about["categories"]!.AsArray().First(static c => (string)c! != "authentication")!); // as the site's own pages divide them
        var folder = $"{Snapshot}/shadcn/blocks/{block}";
        var files = Directory.EnumerateFiles($"{folder}/components", "*.tsx").Order(StringComparer.Ordinal).Prepend($"{folder}/page.tsx").Select(static f => (Path: f.Replace('\\', '/'), Text: InLucide(File.ReadAllText(f)))).ToList();
        var beside = files.SelectMany(static f => Regex.Matches(f.Text, @"^export (?:default )?function (\w+)", RegexOptions.Multiline)).Select(static m => m.Groups[1].Value)
            .ToDictionary(static name => name, name => name == "Page" ? Pascal(kind) + "Page" : name, StringComparer.Ordinal);
        // What each takes, and, under its name after a dot, that a class is said of it somewhere in the block.
        Dictionary<string, Shape> Shapes(Dictionary<string, string> names)
        {
            var shapes = files.SelectMany(static f => Regex.Matches(f.Text, @"^export (?:default )?function (\w+)", RegexOptions.Multiline), static (f, m) => (f.Text, Name: m.Groups[1].Value))
                .ToDictionary(static f => f.Name, f => Shape.Of(f.Text, f.Name, names[f.Name]).With(files.SelectMany(g => Regex.Matches(g.Text, $@"<{f.Name}\b[^>]*?\b(side|variant)=""")).Select(static m => m.Groups[1].Value).Distinct()), StringComparer.Ordinal);
            foreach (var said in names.Keys.Where(name => files.Exists(f => Regex.IsMatch(f.Text, $@"<{name}\b[^>]*?\bclassName="))))
            {
                shapes["." + said] = new([], [], false);
            }

            return shapes;
        }

        var whole = beside.ToDictionary(static b => b.Key, b => Pascal(block) + b.Value, StringComparer.Ordinal);
        var classes = new List<(string Name, string Code, string Compiled)>();
        var unread = new List<string>();
        foreach (var (path, text) in files)
        {
            try
            {
                var called = Regex.Match(text, @"^export (?:default )?function (\w+)", RegexOptions.Multiline).Groups[1].Value;
                classes.Add((beside[called], Class(beside), Class(whole)));

                string Class(Dictionary<string, string> names) => string.Concat(Shapes(names)[called].Rows.Select(static r => r.Declared + "\n\n")) + $"public sealed partial class {names[called]} : Component\n{{\n    {Indented(new ExampleTranslator(tables, names, Shapes(names)).Translate(text).Class, 4)}\n}}";
            }
            catch (NotSupportedException why)
            {
                unread.Add($"{path}{(why is Unread { Line: var line } ? $"({line})" : "")}: the block {block} {why.Message}: teach examples.cs, or put it in blocksLater.");
            }
        }

        if (args.Contains("--unread"))
        {
            unread.ForEach(Console.WriteLine);
        }

        var waits = blocksLater.Contains(block);
        if (unread.Count > 0 || waits)
        {
            stops.AddRange(unread.Count == 0 ? [$"the block {block} can be read whole: take it out of blocksLater."] : waits ? [] : unread);
            continue;
        }

        written++;
        source.Append(string.Concat(classes.Select(static c => $"\n{c.Compiled}\n")));
        draws.Append(CultureInfo.InvariantCulture, $"        \"{block}\" => {Pascal(block)}{classes[0].Name},\n");
        list.Append(CultureInfo.InvariantCulture, $"        new(\"{block}\", \"{says}\", \"{kind}\",\n        [\n{string.Concat(classes.Select(c => $"            new(\"{c.Name}.cs\", \"\"\"\n                {Indented(c.Code, 16)}\n                \"\"\"),\n"))}        ]),\n");
    }

    stops.AddRange(blocksLater.Where(static block => !Directory.Exists($"{Snapshot}/shadcn/blocks/{block}")).Select(static block => $"shadcn has no block {block} any more: take it out of blocksLater."));
    output[$"{Site}/Generated/Blocks.g.cs"] = source
        .Append("\n/// <summary>A block, by the name shadcn gives it.</summary>\npublic sealed partial class KitBlockOf : Component\n{\n    public required string Name { get; set; }\n\n    protected override Component? Render() => Name switch\n    {\n").Append(draws).Append("        _ => null,\n    };\n}\n")
        .Append("\npublic static partial class KitBlocks\n{\n    /// <summary>Every block there is, in shadcn's order, with its files.</summary>\n    public static IReadOnlyList<KitBlock> All { get; } =\n    [\n").Append(list).Append("    ];\n}\n").ToString();
    return written;

    // <IconPlaceholder lucide="PlusIcon" tabler="…" className="size-4" />: one icon in several packages' names, of which Lucide's is ours. Its lines stay, so that
    // what can't be read is named where it stands.
    static string InLucide(string text)
    {
        var drawn = new SortedSet<string>(StringComparer.Ordinal);
        var made = Regex.Replace(text, @"<IconPlaceholder\s([^>]*?)/>", icon =>
        {
            var name = Regex.Match(icon.Groups[1].Value, @"lucide=""(\w+)""").Groups[1].Value;
            drawn.Add(name);
            return $"<{name}{Regex.Replace(icon.Groups[1].Value, @"\b(?:lucide|tabler|hugeicons|phosphor|remixicon)=""\w+""", "").TrimEnd(' ').Insert(0, " ")}/>";
        });
        return Regex.Replace(made, @"import \{ IconPlaceholder \} from ""[^""]+""", $"import {{ {string.Join(", ", drawn)} }} from \"lucide-react\"");
    }
}

// The cards of shadcn's front page (snapshot/shadcn/cards), each as a component, and the grid they stand in, whose columns index.tsx says. What examples.cs
// can't read is left out of the grid by name.
(List<string> Written, List<string> Skipped) WriteCards()
{
    var written = new List<string>();
    var skipped = new List<string>();
    var source = new StringBuilder(Notice("//", "") + "#nullable enable\nusing System.Globalization;\n\nnamespace Rask.Site.Kit;\n");
    var index = File.ReadAllText($"{Snapshot}/shadcn/cards/index.tsx");
    var grid = Regex.Match(index, @"<div className=""(relative z-10 mx-auto grid [^""]*)"">\n(.*?)\n      </div>\n      <div className=""(absolute[^""]*)"" />\n      <div className=""(absolute[^""]*)"" />", RegexOptions.Singleline);
    var around = Regex.Match(index, @"data-slot=""demo""\s+className=""([^""]*)""");
    if (!grid.Success || !around.Success)
    {
        stops.Add("shadcn lays its cards out in another way (cards/index.tsx): teach WriteCards.");
        return (written, skipped);
    }

    var files = Regex.Matches(index, @"import \{ (\w+) \} from ""\./([\w-]+)""").ToDictionary(static i => i.Groups[1].Value, static i => i.Groups[2].Value, StringComparer.Ordinal);
    var columns = new List<string>();
    var codes = new StringBuilder();
    foreach (Match column in Regex.Matches(grid.Groups[2].Value, @"^        <div className=""([^""]*)"">\n(.*?)^        </div>", RegexOptions.Multiline | RegexOptions.Singleline))
    {
        var cards = new List<string>();
        foreach (var name in Regex.Matches(Regex.Replace(column.Groups[2].Value, @"\{/\*.*?\*/\}", ""), @"<([A-Z]\w+) />").Select(static c => c.Groups[1].Value))
        {
            if (!files.TryGetValue(name, out var file))
            {
                // An example, run by .NET, and the page of these cards starts none. The card shadcn has put by in this column (commented out) stands in for it.
                skipped.Add($"{name} (an example that needs the app; it has its page)");
                if (Regex.Match(column.Groups[2].Value, @"\{/\* <(\w+) /> \*/\}") is not { Success: true } by || !files.TryGetValue(by.Groups[1].Value, out file))
                {
                    continue;
                }
            }

            try
            {
                var example = new ExampleTranslator(tables).Translate(InLucide(Neutral(File.ReadAllText($"{Snapshot}/shadcn/cards/{file}.tsx"))));
                source.Append(CultureInfo.InvariantCulture, $"\npublic sealed partial class {Called(file)} : Component\n{{\n    {Indented(example.Class, 4)}\n}}\n");
                cards.Add($"KitCard.Name(\"{file}\")[{Called(file)}]");
                written.Add(file);
                codes.Append(CultureInfo.InvariantCulture, $"        new(\"{file}\", {Called(file)}, \"\"\"\n            {Indented(example.Shown, 12)}\n            \"\"\"),\n");
            }
            catch (NotSupportedException why)
            {
                stops.Add($"{Snapshot}/shadcn/cards/{file}.tsx{(why is Unread { Line: var read } ? $"({read})" : "")}: the card {why.Message}: teach examples.cs.");
            }
        }

        if (cards.Count > 0)
        {
            columns.Add($"Div.Class(\"{column.Groups[1].Value}\")[\n    {string.Join(",\n    ", cards)}\n]");
        }
    }

    stops.AddRange(cardWords.Keys.Where(static word => !Array.Exists(Directory.GetFiles($"{Snapshot}/shadcn/cards", "*.tsx"), file => File.ReadAllText(file).Contains(word, StringComparison.Ordinal))).Select(static word => $"no card says \"{word}\" any more: take it out of cardWords."));
    source.Append(CultureInfo.InvariantCulture, $"\n/// <summary>The cards of shadcn's front page, in its columns.</summary>\npublic sealed partial class KitCards : Component\n{{\n    protected override Component? Render() =>\n        Div.Class(\"{around.Groups[1].Value}\")[\n            Div.Class(\"{grid.Groups[1].Value}\")[\n                {Indented(string.Join(",\n", columns), 16)}\n            ],\n            Div.Class(\"{grid.Groups[3].Value}\"),\n            Div.Class(\"{grid.Groups[4].Value}\")\n        ];\n}}\n");
    source.Append(CultureInfo.InvariantCulture, $"\n/// <summary>Each of them with its code.</summary>\npublic sealed partial class KitCardCodes : Component\n{{\n    private static (string Name, Component Card, string Code)[] All =>\n    [\n{codes.ToString().Replace("        new(", "        (", StringComparison.Ordinal)}    ];\n\n    protected override Component? Render() => [.. All.Select(static card => KitCardCode.Name(card.Name).Code(card.Code).Key(card.Name)[card.Card])];\n}}\n");
    output[$"{Site}/Generated/Cards.g.cs"] = source.ToString();
    return (written, skipped);

    static string Called(string file) => Pascal(file) is var name && name.EndsWith("Card", StringComparison.Ordinal) ? name : name + "Card";

    string Neutral(string text) => Regex.Replace(cardWords.Aggregate(text, static (said, word) => said.Replace(word.Key, word.Value, StringComparison.Ordinal)),
        @"const qrCells = \[.*?\n\]", $"const qrCells = [{string.Join(", ", qrCode.Select(static line => $"\"{line}\""))}]", RegexOptions.Singleline);

    // Hugeicons' drawings, by Lucide's names (icon-aliases.txt): <HugeiconsIcon icon={Cancel01Icon} strokeWidth={2} /> is <Cancel01Icon />.
    static string InLucide(string text) => Regex.Replace(Regex.Replace(text, @"import \{ HugeiconsIcon \} from ""@hugeicons/react""\n", "").Replace("@hugeicons/core-free-icons", "lucide-react", StringComparison.Ordinal),
        @"<HugeiconsIcon\s([^>]*?)/>", static icon => $"<{Regex.Match(icon.Groups[1].Value, @"icon=\{(\w+)\}").Groups[1].Value} {Regex.Replace(icon.Groups[1].Value, @"icon=\{\w+\}|strokeWidth=\{2\}", "").Trim()} />");
}

// shadcn's pages, as the comments of the parts they are about; one of a recipe, which is no part, stands on its first example. And what was left out
// of shadcn's text, by the rule that did.
void WriteComments()
{
    // The code of a page that is a library's of React's, and what stands for it: by its own hash, so a word shadcn changes in it stops the run.
    var blocks = JsonNode.Parse(File.ReadAllText("scripts/shadcn/written.json"))!.AsObject().Where(static w => w.Value!["shows"] is not null)
        .ToDictionary(static w => (string)w.Value!["original"]!, static w => (w.Key, Shows: w.Value!["shows"]!.AsArray().Select(static s => (string)s!).ToArray()), StringComparer.Ordinal);
    var asked = new HashSet<string>(StringComparer.Ordinal);
    foreach (var component in guides.Concat(documented.Order(StringComparer.Ordinal)))
    {
        var isGuide = guides.Contains(component);
        string[] own = [.. parts.Where(p => p.Component == component && !nothing.Contains(p.Name)).Select(static p => p.Name)];
        var page = Array.Find(own, p => string.Equals(p, component.Replace("-", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase)) ?? own.FirstOrDefault(); // ResizablePanelGroup has the page of Resizable
        var file = isGuide ? $"{Site}/Generated/Guides.g.cs" : own.Length == 0 ? $"{Site}/Generated/Examples.g.cs" : $"{Kit}/Generated/{Pascal(component)}.g.cs";
        var text = output.GetValueOrDefault(file) ?? Notice("//", "") + $"#nullable enable\nnamespace {(isGuide ? "Rask.Site.Kit" : "Rask")};\n";
        var comment = new KitComment(component, Mdx(component), own, kit, prose, examples.Written, code => new ExampleTranslator(tables).Block(code), text => Block(component, text));
        if (page is not null && kit.Summary("Ui" + page) is { } summary && drawings.Hand.Speaks("Ui" + page) && drawings.Hand.About("Ui" + page) is not null)
        {
            stops.Add($"Ui{page} has the page of {component}, whose summary is shadcn's sentence: say `{summary.Value}` under <para><b>API Reference</b></para>.");
        }

        var (whole, about) = comment.Write(page, page is null ? null : Regex.Match(Said(text, "Ui" + page), "<summary>(.*)</summary>") is { Success: true } made ? made.Groups[1].Value : null, isGuide ? "Get Started" : null);
        List(whole);
        Say(isGuide ? Pascal(component) + "Guide" : page is null ? Pascal(component) + "DemoExample" : "Ui" + page, _ => whole);
        foreach (var (part, remarks) in about)
        {
            Say("Ui" + part, before => before + remarks);
        }

        output[file] = text;
        missing += comment.Missing.Count;

        void Say(string type, Func<string, string> says)
        {
            text = Declared(text, type) is { Success: true } there
                ? text[..there.Index] + says(there.Groups[1].Value) + text[(there.Index + there.Groups[1].Length)..]
                : $"{text}\n{says("")}public partial class {type};\n";
        }
    }

    foreach (var (kind, shown) in Charts())
    {
        var file = $"{Site}/Generated/Examples.g.cs";
        var name = kind + "-charts";
        var comment = new KitComment(name, ChartPage(kind, shown), [], kit, prose, examples.Written, static _ => throw new InvalidOperationException(), static _ => null);
        var there = Declared(output[file], Pascal(shown[0].Name) + "Example");
        var (whole, _) = comment.Write(null, null, "Charts");
        List(whole);
        output[file] = output[file].Insert(there.Index, whole);
        missing += comment.Missing.Count;
    }

    stops.AddRange(blocks.Where(b => !asked.Contains(b.Key)).Select(static b => $"written.json has the block {b.Value.Key}, which no page shows any more."));
    output["scripts/shadcn/left-out.md"] = "What shadcn's pages say and the kit's do not, under the rule of prose.cs or docs.cs that left it out. Written by generate.cs.\n"
        + string.Concat(prose.Left.GroupBy(static l => l.About, StringComparer.Ordinal).OrderBy(static g => g.Key, StringComparer.Ordinal).Select(static g => $"\n## {char.ToUpperInvariant(g.Key[0])}{g.Key[1..]}\n\n{string.Concat(g.Select(static l => $"- {l.Page}: {l.Sentence.ReplaceLineEndings(" ")}\n"))}"));

    // Which charts stand on one page of shadcn's site, in its order: export const charts = { area: [{ id: "chart-area-interactive", fullWidth: true }, …], … }
    List<(string Kind, List<(string Name, bool IsWide)> Shown)> Charts()
    {
        var groups = Regex.Matches(File.ReadAllText($"{Snapshot}/shadcn/charts/pages/charts.tsx"), @"^  (\w+): \[\n(.*?)^  \],", RegexOptions.Multiline | RegexOptions.Singleline)
            .Select(static g => (g.Groups[1].Value, Regex.Matches(g.Groups[2].Value, @"\{([^}]*)\}").Select(static c => (Regex.Match(c.Groups[1].Value, @"id: ""([\w-]+)""").Groups[1].Value, c.Groups[1].Value.Contains("fullWidth: true", StringComparison.Ordinal))).ToList())).ToList();
        var grouped = groups.SelectMany(static g => g.Item2).Select(static c => c.Item1).ToHashSet(StringComparer.Ordinal);
        stops.AddRange(Directory.EnumerateFiles($"{Snapshot}/shadcn/charts", "*.tsx").Select(static f => Path.GetFileNameWithoutExtension(f)).Where(chart => !grouped.Contains(chart)).Select(static chart => $"{chart} stands on none of shadcn's pages of charts (charts.tsx)."));
        return groups.Count > 0 ? groups : throw new InvalidDataException("charts.tsx names its charts in a way that isn't known.");
    }

    // shadcn's site has no text for these pages: their title is its own, each chart is headed by what its card says after the kind ("Area Chart - Linear").
    static string ChartPage(string kind, List<(string Name, bool IsWide)> shown)
    {
        var titled = shown.ConvertAll(static c => (c.Name, c.IsWide, Title: Regex.Match(File.ReadAllText($"{Snapshot}/shadcn/charts/{c.Name}.tsx"), "<CardTitle>([^<]*)</CardTitle>").Groups[1].Value));
        var heads = titled.ConvertAll(static c => c.Title.Split(" - ", 2) is [_, var after] ? after : c.Title);
        var named = heads.Where((_, i) => titled[i].Title.Contains(" - ", StringComparison.Ordinal)).Select(static h => h.ToLowerInvariant()).ToList();
        var fits = named.Count;
        while (string.Join(", ", named.Take(fits)).Length > 80)
        {
            fits--;
        }

        return $"---\ntitle: {Pascal(kind)} Charts\ndescription: Ready-to-use {kind} charts: {string.Join(", ", named.Take(fits))}{(fits < named.Count ? " and more" : "")}.\n---\n"
            + string.Concat(titled.Select((c, i) => $"\n## {heads[i]}\n\n<ComponentPreview name=\"{c.Name}\" previewClassName=\"{(c.IsWide ? "*:w-full" : "*:w-full *:max-w-md")}\" />\n"));
    }

    string[]? Block(string component, string text)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        if (blocks.TryGetValue(hash, out var found))
        {
            asked.Add(hash);
            return found.Shows;
        }

        // Of a recipe, which is a library's of React's from end to end.
        if (blocks.Values.Any(b => b.Key.StartsWith(component + "/", StringComparison.Ordinal)))
        {
            stops.Add($"{component} shows code that has no line in written.json, {hash}: {text.ReplaceLineEndings(" ")[..Math.Min(text.Length, 200)]}");
        }

        return null;
    }

    // How a page goes dark is a page for each framework: its first page says what it is, and Vite's how, for an app that is only the browser's.
    static string Mdx(string component) => File.ReadAllText($"{Snapshot}/shadcn/docs/{component}.mdx") is var text && component == "dark-mode"
        ? text[..(text.IndexOf("\n---\n", StringComparison.Ordinal) + 5)] + Regex.Replace(File.ReadAllText($"{Snapshot}/shadcn/docs/{component}-vite.mdx"), @"\A---\n.*?\n---\n", "", RegexOptions.Singleline)
        : text;

    // A page's line in the index an assistant reads (llms.txt), as the site writes it: its title, where it is, and what it opens with.
    void List(string whole)
    {
        var page = Regex.Match(whole, @"<page address=""/docs/components/([\w-]+)"" title=""([^""]*)""");
        var (address, title, group) = (page.Groups[1].Value, page.Groups[2].Value, Regex.Match(whole, @" group=""([^""]*)""").Groups[1].Value);
        var opens = Regex.Replace(Regex.Match(whole, "<summary>(.*?)</summary>").Groups[1].Value, "<[^>]*>|[*`]", "");
        listed.Add((group switch { "Get Started" => 0, "" => 1, _ => 2 }, address, $"- [{System.Net.WebUtility.HtmlDecode(title)}](https://rask.sh/docs/components/{address}.md): {System.Net.WebUtility.HtmlDecode(opens)}\n"));
    }

    // The class of that name with the comment before it.
    static Match Declared(string text, string type) => Regex.Match(text, $@"^((?:///.*\n)*)public (?:sealed |abstract |static )?partial class {type}(?=[ ;\n])", RegexOptions.Multiline);

    static string Said(string text, string type) => Declared(text, type).Groups[1].Value;
}

// The kit's part of llms.txt, which the site's own test holds to its pages (LlmsTextTests). What stands before its first line is the site's.
void WriteIndex()
{
    var index = File.ReadAllText("llms.txt");
    var at = index.IndexOf("- [", index.IndexOf("\n## UI components (Rask.Ui)\n", StringComparison.Ordinal), StringComparison.Ordinal);
    output["llms.txt"] = index[..at] + string.Concat(listed.OrderBy(static l => l.Group).ThenBy(static l => l.Address, StringComparer.Ordinal).Select(static l => l.Line));
}

// ---- What is read -----------------------------------------------------------------------------------------------------------------

sealed partial class Part
{
    // recharts' part it is another name of.
    public string? Alias { get; init; }
}

sealed record Axis(string Name, string? Default, (string Value, string Classes)[] Values);

sealed record Cva(string Base, Axis[] Axes);

sealed class ClassRule(string name, IReadOnlyList<string> words, bool sized)
{
    public string Name { get; } = name;
    public IReadOnlyList<string> Words { get; } = words;

    // What the markup carries: the rule's name, the names other classes look for, and that it has a size of its own.
    public string Class { get; } = string.Join(' ', words.Where(static w => w is "group" or "peer" || w.StartsWith("group/", StringComparison.Ordinal) || w.StartsWith("peer/", StringComparison.Ordinal)).Prepend("ui-" + name).Concat(sized ? ["ui-size-own"] : []));
}

sealed partial class Part(string name, string component)
{
    public string Name { get; } = name;
    public string Component { get; } = component;
    public Dictionary<string, string?> Defaults { get; } = new(StringComparer.Ordinal);
    public List<ClassRule> Rules { get; } = [];
    public List<Axis> Axes { get; } = [];
    public Dictionary<string, string> Styles { get; } = new(StringComparer.Ordinal);
    public List<string> Written { get; } = [];
    public string? Source { get; set; }
    public string? Borrowed { get; set; }
    public List<Axis> Lent { get; } = [];
    public Dictionary<string, string> Owners { get; } = new(StringComparer.Ordinal);
    public IReadOnlyList<Node> Over { get; set; } = [];
    public Dictionary<string, bool?> Truths { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Numbers { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Imports { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<JsxElement, List<(Node Test, string Yes, string? No)>> Forks { get; } = new(ReferenceEqualityComparer.Instance);
    public Dictionary<string, string[]> Takes { get; } = new(StringComparer.Ordinal);
    public Dictionary<JsxElement, string> ClassOf { get; } = new(ReferenceEqualityComparer.Instance);
    public Dictionary<string, string> Words { get; } = new(StringComparer.Ordinal); // the file's own: SIDEBAR_WIDTH
    public List<(Node Test, JsxElement Drawn)> Earlier { get; } = [];
    public Dictionary<string, List<(Node Test, JsxElement Drawn)>> Given { get; } = new(StringComparer.Ordinal);
    public string? Without { get; set; }
    public JsxElement? Root { get; set; }
    public JsxElement? Main { get; set; }
    public ClassRule? MainRule { get; private set; }

    public ClassRule Add(string name, IReadOnlyList<string> words, bool main, bool sized = false)
    {
        var rule = new ClassRule(Rules.Exists(r => r.Name == name) ? name + "-" + (Rules.Count + 1) : name, words, sized);
        Rules.Add(rule);
        if (main)
        {
            MainRule = rule;
        }

        return rule;
    }

    // The variants, and the props that are only a data attribute with a default: `size = "default"` of an alert dialog.
    public IEnumerable<Axis> Choices() => Axes.Concat(Lent).Concat(Defaults
        .Where(d => (d.Value is not null || Takes.ContainsKey(d.Key)) && Axes.TrueForAll(a => a.Name != d.Key) && Values(d.Key) is not null)
        .Select(d => new Axis(d.Key, d.Value, Values(d.Key)!)));

    private (string, string)[]? Values(string prop) => (Name, prop) switch
    {
        // Said by another part's type, not by the part's own.
        ("FieldLegend", "variant") => [("legend", ""), ("label", "")],
        ("Separator" or "ButtonGroupSeparator" or "Tabs", "orientation") => [("horizontal", ""), ("vertical", "")],
        ("InputGroupButton", "variant") => [("ghost", ""), ("default", ""), ("outline", ""), ("secondary", ""), ("destructive", ""), ("link", "")],
        ("MessageScrollerButton", "direction") => [("end", ""), ("start", "")],
        ("NativeSelect", "size") => [("default", ""), ("sm", "")],
        _ when Takes.TryGetValue(prop, out var values) => [.. values.Select(static v => (v, ""))],
        _ => null,
    };
}
