namespace Rask.Core.Live;

/// <summary>
///     One host's own <see cref="LiveOptions" />: a singleton of its services, each value null until its <c>MapRask</c>
///     names it, so two hosts in one process each write their own URLs and build their own bundle.
/// </summary>
internal sealed class HostLiveOptions
{
    /// <summary>The host's <see cref="LiveOptions.PathBase" />, normalized.</summary>
    internal string? PathBase { get; set; }

    /// <summary>The host's <see cref="LiveOptions.MinifyScopedAssets" />.</summary>
    internal bool? MinifyScopedAssets { get; set; }

    /// <summary>The assembly of the app's root component, whose stylesheet and kit the document is drawn with.</summary>
    internal System.Reflection.Assembly? App { get; set; }
}
