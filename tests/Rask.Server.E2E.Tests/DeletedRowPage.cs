using Rask.Core;
using Rask.Core.Components;
using Rask.Core.Virtualization;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     Three lists whose rows a reader deletes with the keyboard: at once, from the row's menu with a question, and from a dialog the page opens and
///     closes with the render that takes the row. The browser host draws it too.
/// </summary>
public sealed partial class DeletedRowPage : Component
{
    private readonly List<string> _plain = ["a", "b", "c"];
    private readonly List<string> _menus = ["a", "b", "c"];
    private readonly List<string> _dialogs = ["a", "b", "c"];
    private string? _asked;
    private readonly List<string> _many = [.. Enumerable.Range(0, 400).Select(n => $"r{n}")];
    private int _edited;
    private string? _open;
    private int _step = 1;

    protected override Component? Render() =>
        Div[
            P.Id("edited")[$"edited {_edited}"],
            Button.Id("elsewhere").OnClick(() => _plain.Remove("a"))["Delete a from here"],
            Button.Id("later").OnClick(async () =>
            {
                await Task.Delay(700);
                _plain.Remove("a");
            })["Somebody else deletes a"],
            Section.Id("plain")[
                _plain.Count == 0
                    ? P["Nothing here."]
                    : Table[Tbody[_plain.Select(id => Tr.Key(id)[
                        Td[id],
                        Td[
                            Button.Id($"plain-edit-{id}").OnClick(() => _edited++)["Edit"],
                            Button.Id($"plain-delete-{id}").OnClick(() => _plain.Remove(id))["Delete"]]])]]
            ],
            Ul.Id("menus")[_menus.Select(id => Li.Key(id)[
                id,
                Ui.Dropdown[
                    Ui.Button.Id($"menus-more-{id}")["…"],
                    Ui.Menu[Ui.MenuItem.OnClick(() => _menus.Remove(id)).Confirm($"Delete {id}?")["Delete"]]]])],
            Ul.Id("dialogs")[_dialogs.Select(id => Li.Key(id)[
                id,
                Button.Id($"dialogs-delete-{id}").OnClick(() => _asked = id)["Delete"]])],
            // Only the rows in view are drawn, and scrolling takes them away as deleting does.
            Virtualize.Items(
                ctx => Div.Id("many").Style("height:200px;overflow:auto;position:relative").OnScroll(ctx.OnScroll)[ManyRows(ctx)],
                _many,
                ItemSize: 30,
                InitialClientHeight: 200),
            // No row goes here: one is drawn as another element under its own key, and a panel makes way for the next.
            Div.Id("redrawn")[
                _open is "a" ? Section.Key("a")[Button.Id("redrawn-close-a").OnClick(() => _open = null)["Close"]] : Div.Key("a")[Button.Id("redrawn-open-a").OnClick(() => _open = "a")["Open"]],
                Div.Key("b")[Button.Id("redrawn-open-b")["Open"]]],
            Div.Id("steps")[Div.Key(_step)[Button.Id($"steps-next-{_step}").OnClick(() => _step++)["Next"]]],
            Dialog.Id("ask").Data(("rask-modal", "any"), ("rask-modal-open", _asked is null ? "false" : "true"))[
                Button.Id("ask-yes").OnClick(() =>
                {
                    _dialogs.Remove(_asked!);
                    _asked = null;
                })["Yes"]],
            Ui.Confirm.Heading("Sure?").No("No").Yes("Yes")
        ];

    private IEnumerable<Component> ManyRows(VirtualizationContext<string> ctx)
    {
        yield return ctx.Above;
        foreach (var item in ctx.VisibleItems)
        {
            yield return Div.Key(item.Value).Style("height:30px")[Button.Id($"many-{item.Value}").OnClick(() => _many.Remove(item.Value!))["Delete"]];
        }

        yield return ctx.Below;
    }
}
