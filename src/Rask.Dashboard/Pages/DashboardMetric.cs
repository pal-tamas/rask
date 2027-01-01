namespace Rask.Dashboard.Pages;

/// <summary>One figure: what it counts, the number, and a line under it — in a card of its own unless it sits in one.</summary>
/// <remarks>
/// Flux's dashboard figure: a line of text, the value as a heading under it, and Flux's text below. A colour
/// paints the line under the value, which is where the reason a figure is worth noticing is written.
/// </remarks>
internal sealed partial class DashboardMetric : Component
{
    public required string Label { get; set; }

    public string? Value { get; set; }

    public string? Caption { get; set; }

    /// <summary>Something is wrong: painted red.</summary>
    public bool? Danger { get; set; }

    /// <summary>Worth a look: painted amber.</summary>
    public bool? Warning { get; set; }

    public LucideIcon? Icon { get; set; }

    /// <summary>Drawn without a card, for a figure inside a card already.</summary>
    public bool? Bare { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Bare is true ? Figure() : InACard();

    private Component Figure() =>
        Div.Class("flex flex-col gap-1")[
            P.Class("text-sm text-muted-foreground")[Label],
            P.Class("text-2xl font-semibold tabular-nums")[Value],
            CaptionLine()
        ];

    private Component InACard() =>
        Ui.Card.Sm[
            Ui.CardHeader[
                Ui.CardDescription[Label],
                Ui.CardTitle.Class("text-2xl font-semibold tabular-nums")[Value],
                Icon is { } icon ? Ui.CardAction.Class("text-muted-foreground [&_svg]:size-4")[icon] : null
            ],
            Caption is null ? null : Ui.CardContent[CaptionLine()]
        ];

    private Component? CaptionLine() => Caption is null ? null : P.Class("text-sm", DashboardParts.Ink(Danger, Warning) ?? "text-muted-foreground")[Caption];
}
