namespace Rask.Generators.Shared;

/// <summary>
///     A <c>BelongsToTenant&lt;ProductCategory&gt;? Category</c> as the read face of its shared aggregate shows it: the tenant in
///     flight's id (<c>CategoryId</c>) and the navigation to the row it names (<c>Category</c>), both read off the face's
///     sharing row for that tenant.
/// </summary>
/// <param name="Name">The reference's name, and the navigation's: <c>Category</c>.</param>
/// <param name="KeyName">The id's name, and the sharing table's column: <c>CategoryId</c>.</param>
/// <param name="KeyTypeName">The referenced aggregate's key type, fully qualified.</param>
/// <param name="TargetReadType">The referenced aggregate's read face, fully qualified.</param>
/// <param name="Shown">The attributes the reference shows its id by (<c>[Display]</c>), or null.</param>
internal sealed record ReadTenantValue(string Name, string KeyName, string KeyTypeName, string TargetReadType, string? Shown);
