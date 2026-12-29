namespace Rask.Core.Live;

/// <summary>
///     Per-app live-runtime options exposed through
///     <c>services.AddRask(o => o.DiffMode = ...)</c>. Defaults are tuned for the
///     "byte-savings out of the box" experience: <see cref="DiffMode" /> is
///     <see cref="LiveDiffMode.Auto" /> so a fresh app sees counter updates and
///     similar in-place state changes ship as a handful of bytes instead of the
///     whole rendered body. Override to <see cref="LiveDiffMode.DisabledFull" />
///     for bit-for-bit pre-codec behaviour, or to <see cref="LiveDiffMode.Forced" />
///     for testing the diff path unconditionally.
/// </summary>
/// <settings section="Rask:Live" page="configuration" />
public sealed class RaskLiveOptions
{
    private string _pathBase = string.Empty;
    /// <summary>
    ///     What a change of a page is sent as: <c>Auto</c>, what changed when that is less than the page; <c>DisabledFull</c>, always the
    ///     page; <c>Forced</c>, always what changed.
    /// </summary>
    public LiveDiffMode DiffMode { get; set; } = LiveDiffMode.Auto;

    /// <summary>
    ///     The most pages open at once. One more is answered with 503 and <c>Retry-After</c>. <c>0</c> is no limit; set one where anybody can
    ///     reach the app, after the memory its largest page takes.
    /// </summary>
    public int MaxSessions { get; set; }

    /// <summary>Whether the components' CSS is made small before it is sent. Unset: yes, but not in Development.</summary>
    public bool? MinifyScopedAssets { get; set; }

    /// <summary>
    ///     The prefix every address of Rask stands under, so that two apps share a site: <c>"/new"</c>. The one given to <c>MapRask</c> wins.
    /// </summary>
    public string PathBase
    {
        get => _pathBase;
        set => _pathBase = RaskPath.Normalize(value);
    }
}
