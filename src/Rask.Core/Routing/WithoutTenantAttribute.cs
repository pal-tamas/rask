namespace Rask.Core.Routing;

/// <summary>
///     Makes a page one that is opened with no tenant in flight, in an app that requires one
///     (<c>services.RequireTenant(chooseAt: …)</c>): the partners list an administrator chooses from, a page about the
///     whole app. On a layout it covers every page under it.
/// </summary>
/// <example>
///     <code>
///     [WithoutTenant]
///     [Route("/suppliers")]
///     public sealed partial class SuppliersPage : Component { … }
///     </code>
/// </example>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class WithoutTenantAttribute : Attribute;
