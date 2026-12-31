namespace Rask.Site.Frame;

/// <summary>The home page: a whole app as its two files, and how their parts belong together.</summary>
/// <remarks>
///     Every step is a link to its line, and the line lights as the page's target: that is the browser's own, with no script. wwwroot/home.js of Rask.Site
///     adds the light that glides, and keeps the page where it stands.
/// </remarks>
public sealed partial class HomeView : Component
{
    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("home flex min-h-dvh flex-col bg-background text-foreground").Data("show", "")[
            Header.Class("app-navbar sticky top-0 z-30 bg-background/85 pt-[env(safe-area-inset-top)] backdrop-blur-md")[
                Div.Class("mx-auto flex h-13 max-w-[80rem] items-center justify-between pr-2 pl-4 lg:h-14 lg:px-6")[SiteBrand.Address(Address), SiteTabs.Address(Address)]],
            Main[
                Div.Class("mx-auto max-w-[80rem] px-4 pt-3 pb-5 lg:flex lg:items-end lg:justify-between lg:gap-10 lg:px-6 lg:pt-10 lg:pb-8")[
                    H1.Class("font-sans! text-[2rem] leading-[1.08] font-semibold tracking-[-0.035em] lg:text-5xl lg:whitespace-nowrap")["Two files. ", Br.Class("lg:hidden"), "A whole app."],
                    P.Class("mt-2.5 max-w-[24rem] text-[0.9375rem] leading-snug text-pretty text-muted-foreground lg:m-0 lg:w-96 lg:shrink-0 lg:text-base")[
                        "Rask is a web framework for C#. This is a todo app, all of it. Follow what happens in it, line by line."]],
                Div.Class("mx-auto max-w-[80rem] px-2 md:px-6")[
                    Ui.Card.Class("object gap-0 py-0")[
                        Div.Class("steps")[
                            H2.Class("sr-only")["What happens in the app"],
                            Ui.Accordion.Value(Flow.All[0].Name)[
                                Flow.All.Select(flow => Ui.AccordionItem.Key(flow.Name).Value(flow.Name)[
                                    Ui.AccordionTrigger.Class("px-2.5")[flow.Name],
                                    Ui.AccordionContent.Class("pb-2")[Ol.Class("way")[flow.Steps.Select((step, at) => Li.Key(at)[Link(step)])]]])]],
                        Div.Class("files")[
                            P.Class("says").Aria("live", "polite")[Span["Follow a step, or press a line of code."]],
                            Nav.Class("names").Aria("label", "Files")[
                                A.Href("#file-page").Data("file", "page")["TodosPage.cs"],
                                A.Href("#file-todo").Data("file", "todo")["Todo.cs"]],
                            File("page", SourceFile.Page),
                            File("todo", SourceFile.Aggregate)]]],
                Below.Address(Address)]];

    private static Component Link(Step step) =>
        A.Href("#" + Lesson.IdOf(step.Key)).Class("step").Data(("step", step.Key), ("says", step.Says))[Span[step.Says], Small[step.File]];

    private static Component File(string name, SourceFile file) =>
        Section.Id("file-" + name).Class("file file-" + name).Aria("label", file.Name)[
            P.Class("name")[file.Name],
            Div.Class("pane")[CodeLines.File(file)]];
}
