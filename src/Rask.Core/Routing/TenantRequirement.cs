namespace Rask.Core.Routing;

/// <summary>That the app's pages need a tenant, and the page an administrator with none chooses one at.</summary>
/// <param name="ChooseAt">The chooser.</param>
/// <param name="Administration">The built-in tenant that counts as none, as the app keys its tenants; or null.</param>
internal sealed record TenantRequirement(RouteUrl ChooseAt, object? Administration = null);
