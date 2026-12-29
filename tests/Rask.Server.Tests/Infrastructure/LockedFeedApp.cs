using System.Globalization;
using Rask.Core;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>A page that follows a service which raises its event inside its own lock, and whose mount reads that service.</summary>
public sealed partial class LockedFeedApp(LockedFeed feed) : Component
{
    private int _read;

    protected override Component? HeadAssets => Markup.Title["feed"];

    protected override string? HtmlLang => "en";

    protected override async Task OnMount()
    {
        feed.Changed += StateHasChanged;
        await feed.MountGoesOn;
        _read = feed.Read();
    }

    protected override Task OnUnmount()
    {
        feed.Changed -= StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Component? Render() => Main[P[$"read {_read.ToString(CultureInfo.InvariantCulture)}."]];
}

/// <summary>A service of an app's: one lock over what it keeps, held while it tells who follows it.</summary>
public sealed class LockedFeed
{
    private readonly Lock _gate = new();
    private readonly TaskCompletionSource _mount = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _reading = new();
    private int _value;

    public event Action? Changed;

    /// <summary>Awaited by the page's mount.</summary>
    public Task MountGoesOn => _mount.Task;

    /// <summary>Raises the event once the page's mount is asking for the lock this holds, which it does with the page's turn.</summary>
    public void RaiseWhileThePageReads()
    {
        lock (_gate)
        {
            _value = 7;
            _mount.TrySetResult();
            _reading.Wait(WaitFor.HangCeiling);
            Changed?.Invoke();
        }
    }

    /// <summary>What it keeps.</summary>
    public int Read()
    {
        _reading.Set();
        lock (_gate)
        {
            return _value;
        }
    }
}
