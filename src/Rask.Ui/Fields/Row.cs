using Rask.Core.Virtualization;

namespace Rask;

internal static class Row
{
    internal static HTMLDivElement Of(string id, string key, bool picked, string look, string slot, Func<Task> pick) =>
        Markup.Div.Key(key).Id(id).Role("option").Class(look).Aria("selected", picked ? "true" : "false")
            .Data(Pairs.Of(("slot", slot), ("rask-list-text", key), Pairs.When(picked, "selected", "true"))).OnClick(pick);

    internal static Component Words(string text, string? detail, bool picked, string mark) =>
        Markup.Fragment[
            Markup.Span.Class("ui-row")[text, detail is null ? null : Markup.Span.Class("ui-row-detail")[detail]],
            picked ? Markup.Span.Class(mark)[Lucide.Check] : null
        ];
}
