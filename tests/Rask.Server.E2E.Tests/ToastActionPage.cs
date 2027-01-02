using Microsoft.JSInterop;
using Rask.Core;
using Rask.Core.Components;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>A page with a part of its own that says toasts, beside the outlet that draws them. The browser host draws it too.</summary>
public sealed partial class ToastActionPage : Component
{
    private bool _left;

    protected override Component? Render() =>
        Div[
            _left ? P.Id("left")["left"] : ToastSender,
            Button.Id("leave").OnClick(() => _left = true)["Leave"],
            ToastOutlet.Template((messages, dismiss) => Div[messages.Select(m => Div.Key(m.Id)[
                m.Message,
                Button.OnClick(async () =>
                {
                    await m.Action!.Run.Invoke();
                    dismiss(m.Id);
                })[m.Action!.Label]
            ])])
        ];
}

/// <summary>What the toasts' buttons change is shown here.</summary>
public sealed partial class ToastSender(IJSRuntime js) : Component
{
    private int _saved;
    private string _state = "idle";

    protected override Component? Render() =>
        Div[
            P.Id("saved")[$"saved {_saved + _ten.Count}, {_state}"],
            Button.Id("say").OnClick(() => Toast.Error("Not saved.").Action("Save anyway", () => _saved++))["Say"],
            Button.Id("say-slow").OnClick(() => Toast.Error("Not saved.").Action("Save slowly", Slowly))["Say slowly"],
            Button.Id("say-local").OnClick(Local)["Say of a local"]
        ];

    private async Task Slowly()
    {
        _state = "saving";
        await js.InvokeVoidAsync("stored"); // until the journey says so: no clock, and no press, which would wait behind this handler
        (_saved, _state) = (_saved + 1, "idle");
    }

    // The button's handler holds no component: the page that said the toast is the one it is about.
    private void Local()
    {
        var ten = _ten;
        Toast.Error("Not saved.").Action("Add ten", () => ten.Count += 10);
    }

    private readonly Counted _ten = new();

    private sealed class Counted
    {
        internal int Count { get; set; }
    }
}
