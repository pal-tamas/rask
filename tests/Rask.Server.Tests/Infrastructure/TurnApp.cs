using Rask.Core;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     A page whose handler goes on in two stretches at once, as <c>Task.WhenAll</c> over two loads does: the repaint made
///     for one may land in the middle of the other, which changes two fields the page draws beside each other.
/// </summary>
public sealed partial class TurnApp(TurnBoard board) : Component
{
    private int _left;
    private int _right;
    private string _asked = "";

    protected override Component? HeadAssets => Markup.Title["turns"];

    protected override string? HtmlLang => "en";

    protected override Component? Render()
    {
        board.Drawn(_left, _right);

        // As the kit's Ui.Toaster and the host's own are: the toasts showing go with the page.
        var toasts = ToastOutlet.Template(static (messages, _) => Ul[messages.Select(static toast => Li.Key(toast.Id)[toast.Message])]);
        toasts.KeepsAcrossNavigation = false;
        return Main[
            P.Id("pair")[$"left {_left} right {_right}."],
            P.Id("asked")[$"asked {_asked}."],
            Button.Id("both").OnClick(BothAsync)["both"],
            Button.Id("block").OnClick(BlockAsync)["block"],
            Button.Id("leave").OnClick(LeaveBesideARepaintAsync)["leave"],
            Button.Id("tell").OnClick(TellThenLeaveAsync)["tell"],
            Button.Id("long").OnClick(LongAsync)["long"],
            Button.Id("round").OnClick(RoundAsync)["round"],
            Button.Id("cold").OnClick(ColdAsync)["cold"],
            toasts
        ];
    }

    private async Task BothAsync()
    {
        _asked = "working";
        await Task.WhenAll(ChangeAsync(), OtherAsync());
    }

    private async Task ChangeAsync()
    {
        await board.PastTheBudget;
        _left++;
        board.HalfChanged();
        _right++;
        StateHasChanged();
    }

    // Its continuation is repainted before and after it runs: the repaint that lands in the other's middle.
    private async Task OtherAsync()
    {
        await board.OtherGoesOn;
        StateHasChanged();
    }

    // Raises its toast and sends the reader on in one stretch, while the other's repaint is being made.
    private async Task LeaveBesideARepaintAsync()
    {
        _asked = "working";
        await Task.WhenAll(CloseAsync(), OtherAsync());
    }

    private async Task CloseAsync()
    {
        await board.PastTheBudget;
        Toast.Success("Period closed.");
        board.RepaintBegins(Navigator.RequireCurrent());
        Go.To("/there");
    }

    // Raises its toast, and sends the reader on only after something slow: a repaint draws the toast meanwhile.
    private async Task TellThenLeaveAsync()
    {
        await Task.Yield();
        Toast.Success("Period closed.");
        await board.PastTheBudget;
        Go.To("/there");
    }

    // One stretch longer than anybody waits for, then a slow await, then steps.
    private async Task LongAsync()
    {
        await Task.Yield();
        _asked = "saving";
        board.Stretch();
        await board.PastTheBudget;
        for (var step = 1; step <= 3; step++)
        {
            _asked = $"step {step}";
            await board.Step(step);
        }

        _asked = "saved";
    }

    // The first press on a host just started: everything it calls is compiled as it is called, so its one stretch is still
    // running as its budget is spent, and the repaint made then meets it.
    private async Task ColdAsync()
    {
        await Task.Yield();
        Toast.Success("Period closed.");
        Thread.Sleep(TimeSpan.FromMilliseconds(300));
        Go.To("/there");
    }

    // What every save does, with a repaint at each await: several stretches at once, a toast, the way back to the list.
    private async Task RoundAsync()
    {
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => StretchAsync()));
        var round = board.NextRound();
        Toast.Success($"Round {round} saved.");
        StateHasChanged();
        Go.To($"/list/{round}");
    }

    private async Task StretchAsync()
    {
        await Task.Yield();
        _left++;
        Thread.SpinWait(200);
        _right++;
        StateHasChanged();
        await Task.Yield();
    }

    private async Task BlockAsync()
    {
        await Task.Yield();
        _asked = AnswerAsync().Result;
    }

    private static async Task<string> AnswerAsync()
    {
        await Task.Yield();
        return "answered";
    }
}

/// <summary>Holds a <see cref="TurnApp" />'s handler where the test wants it, and notes what every render drew.</summary>
public sealed class TurnBoard
{
    private readonly TaskCompletionSource _pastTheBudget = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _other = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _drawnMeanwhile = new();
    private volatile bool _half;
    private int _torn;

    /// <summary>Awaited by the stretch that changes both fields.</summary>
    public Task PastTheBudget => _pastTheBudget.Task;

    /// <summary>Awaited by the other one.</summary>
    public Task OtherGoesOn => _other.Task;

    /// <summary>How many renders drew one field changed and the other not.</summary>
    public int Torn => Volatile.Read(ref _torn);

    /// <summary>Lets the handler go on.</summary>
    public void GoOn() => _pastTheBudget.TrySetResult();

    /// <summary>
    ///     The other stretch goes on now, and this waits until the repaint made for it has the navigator — or, as it is to wait
    ///     for the page's turn first, for the moment that takes to show.
    /// </summary>
    internal void RepaintBegins(Navigator navigator)
    {
        _other.TrySetResult();
        SpinWait.SpinUntil(
            () =>
            {
                if (!navigator.Moving.TryEnter())
                {
                    return true;
                }

                navigator.Moving.Exit();
                return false;
            },
            TimeSpan.FromMilliseconds(500));
    }

    private readonly ManualResetEventSlim _stretch = new();
    private readonly TaskCompletionSource[] _steps = [.. Enumerable.Range(0, 3).Select(static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))];
    private int _rounds;

    /// <summary>Holds the handler in one stretch until <see cref="EndStretch" />.</summary>
    public void Stretch() => _stretch.Wait(WaitFor.HangCeiling);

    /// <summary>Lets the long stretch end.</summary>
    public void EndStretch() => _stretch.Set();

    /// <summary>Awaited by the long handler at each of its steps, counted from one.</summary>
    public Task Step(int step) => _steps[step - 1].Task;

    /// <summary>Ends a step.</summary>
    public void EndStep(int step) => _steps[step - 1].TrySetResult();

    /// <summary>The number of the round a handler has just finished.</summary>
    public int NextRound() => Interlocked.Increment(ref _rounds);

    /// <summary>Called by each render with what it draws.</summary>
    public void Drawn(int left, int right)
    {
        if (left != right)
        {
            Interlocked.Increment(ref _torn);
        }

        if (_half)
        {
            _drawnMeanwhile.Set();
        }
    }

    /// <summary>
    ///     One field is changed: the other stretch goes on now, and this waits for the render made for it — or, as no render
    ///     is to be made, for the moment that takes to show.
    /// </summary>
    public void HalfChanged()
    {
        _half = true;
        _other.TrySetResult();
        _drawnMeanwhile.Wait(TimeSpan.FromMilliseconds(500));
        _half = false;
    }
}
