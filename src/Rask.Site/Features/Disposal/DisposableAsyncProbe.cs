namespace Rask.Site.Features;

public sealed partial class DisposableAsyncProbe : Component, IAsyncDisposable
{
    private DateTimeOffset _mountedAt;

    public Callback<string> Log { get; set; }
    public required int InstanceId { get; set; }

    public ValueTask DisposeAsync() =>
        Log.Invoke($"#{InstanceId} async-disposed (lived {(Clock.Now - _mountedAt).TotalMilliseconds:F0} ms)");

    protected override async Task OnMount()
    {
        _mountedAt = Clock.Now;
        await Log.Invoke($"#{InstanceId} async-mounted");
    }

    protected override Component? Render() =>
        Div.Class("flex gap-2 items-center flex-wrap items-center")[
            Ui.Badge.Color(Ui.Color.Blue).Class("dispose-async-pill")[$"#{InstanceId} alive"],
            Span.Class("text-zinc-500 dark:text-white/70 text-sm")[
                $"Mounted at {TimeZoneInfo.ConvertTime(_mountedAt, Clock.Zone):HH:mm:ss.fff}. Unmount me to fire DisposeAsync()."]
        ];
}
