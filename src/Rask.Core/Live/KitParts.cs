namespace Rask.Core.Live;

/// <summary>What a UI kit draws in every document without the app placing it, said by the kit's module initializer: Rask.Core and the hosts don't reference one.</summary>
internal static class KitParts
{
    /// <summary>The component that draws the dialogs the runtime asks its two questions in.</summary>
    internal static (Type Type, Func<IServiceProvider, Component> Create)? Questions { get; set; }
}
