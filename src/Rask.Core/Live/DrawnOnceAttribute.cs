namespace Rask.Core.Live;

/// <summary>
///     On a component of the framework's own whose lifecycle code does nothing on a page that never starts the app: it follows the address, which such a page
///     leaves by loading another, or waits for something only a handler brings. Every other component with lifecycle code keeps its page live (<see cref="StillPage" />).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class DrawnOnceAttribute : Attribute;
