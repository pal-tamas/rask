namespace TodoApp;

/// <summary>One object: the app and its code in one frame, moving together.</summary>
[Route("/")]
[Route("/a")]
public sealed partial class OneObjectPage : Component
{
    protected override string? PageTitle => "Rask: the whole app is two files";

    protected override Component? Render() =>
        Div.Class("home min-h-dvh bg-background text-foreground").Data("show", "")[
            Bar,
            Main[
                Div.Class("mx-auto max-w-[80rem] px-4 pt-3 pb-5 lg:flex lg:items-end lg:justify-between lg:gap-10 lg:px-6 lg:pt-10 lg:pb-8")[
                    H1.Class("text-[2rem] leading-[1.08] font-semibold tracking-[-0.035em] lg:text-5xl lg:whitespace-nowrap")["Touch the app. ", Br.Class("lg:hidden"), "Watch the code."],
                    P.Class("mt-2.5 max-w-[24rem] text-[0.9375rem] leading-snug text-pretty text-muted-foreground lg:m-0 lg:w-96 lg:shrink-0 lg:text-base")["Rask is a web framework for C#. This todo app is two files, and it is running here."]],
                Div.Class("mx-auto max-w-[80rem] px-2 md:px-6")[
                    Ui.Card.Class("object gap-0 py-0")[
                        Div.Class("stage")[
                            Div.Class("app").Data("app", "")[Div.Class("twin").Aria("hidden", "true"), TodosPage]],
                        Div.Class("says")[
                            P.Class("saying").Aria("live", "polite")[Span["Tick a todo, or press a line of code."]],
                            Span.Class("count").Aria("hidden", "true"),
                            Div.Class("way").Role("group").Aria("label", "What ran, in order")],
                        Ui.Tabs.Class("files gap-0")[
                            Ui.TabsList.Line.Class("w-full justify-start border-t px-2 md:border-t-0 xl:hidden")[
                                Ui.TabsTrigger.Value("page").Class("flex-none font-mono")["TodosPage.cs"],
                                Ui.TabsTrigger.Value("todo").Class("flex-none font-mono")["Todo.cs"]],
                            Ui.TabsContent.Value("page").Class("file file-page")[Name("TodosPage.cs"), Div.Class("pane")[CodeLines.File(SourceFile.Page)]],
                            Ui.TabsContent.Value("todo").Class("file file-todo")[Name("Todo.cs"), Div.Class("pane")[CodeLines.File(SourceFile.Aggregate)]]]]],
                Below]];

    private static Component Name(string file) => P.Class("hidden border-b px-5 py-3 font-mono text-xs text-muted-foreground xl:block")[file];
}
