namespace Rask.Site.Kit;

/// <summary>A block running in a frame at the width of a desktop, a tablet or a phone, or its files. What is chosen is the browser's: no app is started for it.</summary>
public sealed partial class BlockView : Component
{
    private static readonly (string Name, Component Icon)[] Widths = [("Desktop", Lucide.Monitor), ("Tablet", Lucide.Tablet), ("Mobile", Lucide.Smartphone)];

    /// <summary>The block.</summary>
    public required KitBlock Block { get; set; }

    /// <summary>The address of the blocks of its kind, where a link to it leads.</summary>
    public required RouteUrl Among { get; set; }

    /// <summary>The address the block has the window to itself at.</summary>
    public required Func<string, RouteUrl> Alone { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Section.Id(Block.Name).Class("group/block scroll-mt-24 [--wide:100%] has-[[value=tablet]:checked]:[--wide:48rem] has-[[value=mobile]:checked]:[--wide:24.375rem]").Aria("label", Block.Says)[
            Ui.Tabs.Value("preview").Class("gap-4")[
                Div.Class("flex w-full flex-wrap items-center gap-x-4 gap-y-2")[
                    Ui.TabsList[Ui.TabsTrigger.Value("preview")["Preview"], Ui.TabsTrigger.Value("code")["Code"]],
                    A.Href(Among + "#" + Block.Name).Class("min-w-0 flex-1 text-sm font-medium underline-offset-2 hover:underline")[Block.Says.TrimEnd('.')],
                    Fieldset.Class("hidden items-center gap-1 rounded-lg border p-1 lg:flex")[
                        Legend.Class("sr-only")["Width of the preview"],
                        Widths.Select((width, at) => Label.Key(width.Name).Class("flex size-7 cursor-pointer items-center justify-center rounded-md text-muted-foreground has-checked:bg-muted has-checked:text-foreground has-focus-visible:ring-3 has-focus-visible:ring-ring/50 [&_svg]:size-4").Title(width.Name)[
                            Input.Value(width.Name.ToLowerInvariant()).Type(InputType.Radio).Name("width-" + Block.Name).Checked(at == 0).Class("sr-only").Aria("label", width.Name),
                            width.Icon]),
                        Ui.Button.Ghost.IconSm.Href(Alone.Invoke(Block.Name)).Target("_blank").Aria("label", "Open in a new tab")[Lucide.Fullscreen],
                        Ui.Button.Ghost.IconSm.Attributes(("onclick", "this.closest('section').querySelector('iframe').contentWindow.location.reload()")).Aria("label", "Load the preview again")[Lucide.RotateCw]],
                    Code.Class("font-mono text-xs text-muted-foreground")[Block.Name]],
                Ui.TabsContent.Value("preview").Class("rounded-xl bg-muted/60 bg-[radial-gradient(var(--border)_1px,transparent_1px)] bg-size-[20px_20px]")[
                    Iframe.Src(Alone.Invoke(Block.Name).ToString()).Title(Block.Says).Loading(Loading.Lazy).Class("mx-auto h-[50rem] w-full max-w-(--wide) rounded-xl border bg-background transition-[max-width] duration-200 motion-reduce:transition-none").Data("rask-rests", "")],
                Ui.TabsContent.Value("code")[
                    Ui.Tabs.Value(Block.Files[0].Name).Class("gap-3")[
                        Ui.TabsList.Line[Block.Files.Select(file => Ui.TabsTrigger.Key(file.Name).Value(file.Name)[file.Name])],
                        Block.Files.Select(file => Ui.TabsContent.Key(file.Name).Value(file.Name)[CodePane.Source(file.Code).IsLow(true)])]]]];
}
