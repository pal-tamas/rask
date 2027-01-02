namespace Parcels;

/// <summary>Every component of the kit a reader can work, each in a box of its name, with nothing bound and nothing listened to.</summary>
[Route("/everything")]
public sealed partial class EverythingPage : Component
{
    private static readonly string[] Towns = ["Oslo", "Porto"];

    private static readonly Ui.ChartConfig Config = new() { ["desktop"] = new() { Label = "Desktop", Color = "teal" } };

    private static readonly Visits[] Months = [new("January", 186), new("February", 305), new("March", 237)];

    private int _heard;

    private sealed record Visits(string Month, int Desktop);

    private static Component Part(string name, Component drawn) => Div.Key(name).Data("c", name).Class("m-4 w-[32rem]")[drawn];

    protected override Component? Render() =>
    [
        P.Id("heard")[$"heard={_heard}"],
        Button.Id("ready").OnClick(() => _heard++)["ready"],
        Div.Id("listened")[Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button["Listened"]],
            Ui.DropdownMenuContent[Ui.DropdownMenuItem.OnClick(() => _heard++)["Count"]]]],
        Part("Accordion", Ui.Accordion[
            Ui.AccordionItem.Value("refund")[Ui.AccordionTrigger["Refunds?"], Ui.AccordionContent["Thirty days."]],
            Ui.AccordionItem.Value("bulk")[Ui.AccordionTrigger["Discounts?"], Ui.AccordionContent["From ten."]]]),
        Part("AlertDialog", Ui.AlertDialog[
            Ui.AlertDialogTrigger[Ui.Button["Delete"]],
            Ui.AlertDialogContent[Ui.AlertDialogTitle["Sure?"], Ui.AlertDialogCancel["Cancel"], Ui.AlertDialogAction["Continue"]]]),
        Part("Button", Ui.Button["Save"]),
        Part("Calendar", Ui.Calendar),
        Part("Carousel", Ui.Carousel.Class("mx-16")[
            Ui.CarouselContent[Enumerable.Range(1, 4).Select(n => Ui.CarouselItem.Key(n)[$"slide {n}"])],
            Ui.CarouselPrevious, Ui.CarouselNext]),
        Part("Chart", Ui.ChartContainer.Config(Config)[
            Chart.BarChart.Data(Months)[
                Chart.XAxis.DataKey((Visits row) => row.Month),
                Ui.ChartTooltip.Content(Ui.ChartTooltipContent),
                Chart.Bar.DataKey((Visits row) => row.Desktop).Fill("teal")]]),
        Part("Checkbox", Ui.Checkbox.Aria(("label", "Agree"))),
        Part("CodeBlock", Ui.CodeBlock[
            Ui.CodeBlockHeader[Ui.CodeBlockTitle["Terminal"], Ui.CodeBlockActions[Ui.CodeBlockCopyButton.Value("rask new")]],
            Ui.CodeBlockContent["rask new"]]),
        Part("Collapsible", Ui.Collapsible[Ui.CollapsibleTrigger[Ui.Button["Order"]], Ui.CollapsibleContent["Shipped"]]),
        Part("Combobox", Ui.Combobox.Items(Towns)),
        Part("Command", Ui.Command[
            Ui.CommandInput.Placeholder("Search..."),
            Ui.CommandList[Ui.CommandGroup.Heading("Settings")[Ui.CommandItem["Profile"], Ui.CommandItem["Billing"]]]]),
        Part("ContextMenu", Ui.ContextMenu[
            Ui.ContextMenuTrigger["Right click here"],
            Ui.ContextMenuContent[Ui.ContextMenuItem["Back"], Ui.ContextMenuItem["Reload"]]]),
        Part("Dialog", Ui.Dialog[
            Ui.DialogTrigger[Ui.Button["Edit"]],
            Ui.DialogContent[Ui.DialogTitle["Profile"], Ui.Input.Aria(("label", "Name")), Ui.DialogClose[Ui.Button["Cancel"]]]]),
        Part("Drawer", Ui.Drawer[Ui.DrawerTrigger[Ui.Button["Goal"]], Ui.DrawerContent[Ui.DrawerTitle["Move goal"], Ui.Button["Apply"]]]),
        Part("DropdownMenu", Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button["Options"]],
            Ui.DropdownMenuContent[
                Ui.DropdownMenuItem["Team"],
                Ui.DropdownMenuSub[Ui.DropdownMenuSubTrigger["Invite"], Ui.DropdownMenuSubContent[Ui.DropdownMenuItem["Email"]]]]]),
        Part("HoverCard", Ui.HoverCard[
            Ui.HoverCardTrigger.Delay(10).CloseDelay(10)[Ui.Button["Ada"]],
            Ui.HoverCardContent["The first programmer."]]),
        Part("Input", Ui.Input),
        Part("InputOtp", Ui.InputOTP.Name("code").MaxLength(4).Digits[
            Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot, Ui.InputOTPSlot, Ui.InputOTPSlot]]),
        Part("Menubar", Ui.Menubar[
            Ui.MenubarMenu[Ui.MenubarTrigger["File"], Ui.MenubarContent[Ui.MenubarItem["New Tab"]]],
            Ui.MenubarMenu[Ui.MenubarTrigger["Edit"], Ui.MenubarContent[Ui.MenubarItem["Undo"]]]]),
        Part("NativeSelect", Ui.NativeSelect[Ui.NativeSelectOption.Value("oslo")["Oslo"], Ui.NativeSelectOption.Value("porto")["Porto"]]),
        Part("NavigationMenu", Ui.NavigationMenu[Ui.NavigationMenuList[
            Ui.NavigationMenuItem[Ui.NavigationMenuTrigger["Start"], Ui.NavigationMenuContent[P["Installation"]]]]]),
        Part("Popover", Ui.Popover[Ui.PopoverTrigger[Ui.Button["Size"]], Ui.PopoverContent[Ui.PopoverTitle["Dimensions"]]]),
        Part("Questionnaire", Ui.Questionnaire.Items([new("context", Choices: [new("source"), new("tests")])])[
            Ui.QuestionnaireItem.Name("context").Multiple()[
                Ui.QuestionnaireTitle["What to read?"],
                Ui.QuestionnaireChoices[Ui.QuestionnaireChoice.Value("source")["Source files"], Ui.QuestionnaireChoice.Value("tests")["Existing tests"]]]]),
        Part("RadioGroup", Ui.RadioGroup[Ui.RadioGroupItem.Value("free"), Ui.RadioGroupItem.Value("pro")]),
        Part("Resizable", Ui.ResizablePanelGroup.Horizontal.Class("h-20 border")[
            Ui.ResizablePanel.DefaultSize(50)["One"], Ui.ResizableHandle, Ui.ResizablePanel.DefaultSize(50)["Two"]]),
        Part("ScrollArea", Ui.ScrollArea.Class("h-20")[Enumerable.Range(0, 30).Select(n => P.Key(n)[$"line {n}"])]),
        Part("Select", Ui.Select.Items(Towns)),
        Part("Sheet", Ui.Sheet[Ui.SheetTrigger[Ui.Button["Filters"]], Ui.SheetContent[Ui.SheetTitle["Filters"], Ui.Button["Apply"]]]),
        Part("Sidebar", Ui.SidebarProvider[
            Ui.Sidebar.Side(Ui.SidebarSide.Right)[Ui.SidebarContent[Ui.SidebarMenu[Ui.SidebarMenuItem[Ui.SidebarMenuButton["Inbox"]]]]],
            Ui.SidebarInset[Ui.SidebarTrigger]]),
        Part("Slider", Ui.Slider.Value(30)),
        Part("Switch", Ui.Switch.Aria(("label", "Alerts"))),
        Part("Tabs", Ui.Tabs[
            Ui.TabsList[Ui.TabsTrigger.Value("profile")["Profile"], Ui.TabsTrigger.Value("account")["Account"], Ui.TabsTrigger.Value("billing")["Billing"]],
            Ui.TabsContent.Value("profile")["Your name."], Ui.TabsContent.Value("account")["Your email."], Ui.TabsContent.Value("billing")["Your plan."]]),
        Part("Textarea", Ui.Textarea),
        Part("Toggle", Ui.Toggle["Bold"]),
        Part("ToggleGroup", Ui.ToggleGroup[Ui.ToggleGroupItem.Value("left")["Left"], Ui.ToggleGroupItem.Value("right")["Right"]]),
        Part("Tooltip", Ui.Tooltip[Ui.TooltipTrigger[Ui.Button["Hover"]], Ui.TooltipContent["Add to library"]]),
        Div.Class("h-96")
    ];
}
