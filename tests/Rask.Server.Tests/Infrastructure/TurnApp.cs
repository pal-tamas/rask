using Rask.Core;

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
        return Main[
            P.Id("pair")[$"left {_left} right {_right}."],
            P.Id("asked")[$"asked {_asked}."],
            Button.Id("both").OnClick(BothAsync)["both"],
            Button.Id("block").OnClick(BlockAsync)["block"],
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
