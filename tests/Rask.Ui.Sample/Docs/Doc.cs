namespace Parcels.Docs;

public sealed partial class DocPage : Component
{
    public required string Title { get; set; }
    public required string Description { get; set; }

    protected override Component? Render() =>
        Main.Class("mx-auto flex max-w-2xl flex-col gap-6 p-6 [&>h2]:mt-6 [&>h2]:text-xl [&>h2]:font-medium")[
            H1.Class("text-3xl font-semibold")[Title], P.Class("text-muted-foreground")[Description], Children ?? []];
}

public sealed partial class DocText : Component
{
    public required string Text { get; set; }

    protected override Component? Render() => P.Class("leading-7 whitespace-pre-line")[Text.Replace("`", "", StringComparison.Ordinal).Replace("**", "", StringComparison.Ordinal)];
}

public sealed partial class DocCode : Component
{
    public required string Code { get; set; }

    protected override Component? Render() => Pre.Class("overflow-x-auto rounded-lg bg-muted p-4 text-sm")[Markup.Code[Code]];
}

public sealed partial class DocExample : Component
{
    public required string Name { get; set; }
    public required string Code { get; set; }

    protected override Component? Render() =>
        Div.Class("rounded-lg border")[
            Div.Class("flex min-h-40 items-center justify-center p-10").Data("example", Name)[Children ?? []],
            Pre.Class("overflow-x-auto border-t bg-muted p-4 text-sm")[Markup.Code[Code]]];
}

public sealed partial class DocBlock : Component
{
    public required string Name { get; set; }
    public required string Code { get; set; }

    protected override Component? Render() =>
        Div.Class("rounded-lg border")[
            Iframe.Src("/view/" + Name).Title(Name).Class("h-150 w-full rounded-t-lg"),
            Pre.Class("max-h-96 overflow-auto border-t bg-muted p-4 text-sm")[Markup.Code[Code]]];
}

public sealed partial class DocTable : Component
{
    public required IReadOnlyList<(string Step, string Values, string Preset)> Rows { get; set; }

    protected override Component? Render() =>
        Ui.Table[Ui.TableHeader[Ui.TableRow[Ui.TableHead["Step"], Ui.TableHead["Written"], Ui.TableHead["Unset"]]],
            Ui.TableBody[Rows.Select(r => Ui.TableRow.Key(r.Step)[Ui.TableCell[r.Step], Ui.TableCell.Class("whitespace-normal")[r.Values], Ui.TableCell[r.Preset]])]];
}

public sealed partial class DocGrid : Component
{
    public required IReadOnlyList<string[]> Rows { get; set; }

    protected override Component? Render() =>
        Ui.Table[Ui.TableHeader[Ui.TableRow[Rows[0].Select(cell => Ui.TableHead.Key(cell)[cell])]],
            Ui.TableBody[Rows.Skip(1).Select(row => Ui.TableRow.Key(row[0])[row.Select((cell, i) => Ui.TableCell.Key(Rows[0][i]).Class("whitespace-normal")[cell])])]];
}

public sealed partial class DocMissing : Component
{
    public required string Name { get; set; }

    protected override Component? Render() => P.Class("text-sm text-muted-foreground")["An example written by hand: ", Name];
}
