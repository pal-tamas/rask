using Rask.Core.Live;


namespace Rask.Core.ScopedAssets;

/// <summary>
///     A component whose script stands outside the one every page carries. It is fetched where the component is first drawn, by the tag the
///     component hands over in its <c>HeadAssets</c> (<see cref="Tag" />).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class ScriptWhenDrawnAttribute : Attribute
{
    /// <summary>The script's tag of <typeparamref name="T" />, or null where its script is not built.</summary>
    internal static Component? Tag<T>() where T : Component =>
        ScopedAssetRegistry.TryGetJs(typeof(T), out var hash)
            ? Markup.Script.Src(LiveOptions.PathBase + "/_rask/a/" + hash + ".js").Defer()
            : null;
}
