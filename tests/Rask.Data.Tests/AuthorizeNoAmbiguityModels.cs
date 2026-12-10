using Microsoft.AspNetCore.Authorization;
using Rask.Data;

namespace Harbour.Ambiguity;

// A file that says `using Microsoft.AspNetCore.Authorization;` beside `using Rask.Data;` and writes the plain [Authorize]
// — on a class, a method and a property — builds: Rask.Data.props aliases the name, so it is no CS0104. The usings above
// are the point of this file; a project of its own, outside the Rask.Data namespace, so the alias is what resolves the name.
[Authorize(Roles = "Keeper")]
public sealed class Lantern
{
    [Authorize(Policy = "Lighthouse")]
    public void Light()
    {
    }

    [Authorize(Roles = "Purser")]
    public decimal Oil { get; set; }
}

/// <summary>What the name <c>[Authorize]</c> is in a file that imports both namespaces.</summary>
public static class NoAmbiguityProbe
{
    /// <summary>The attribute type each of the three targets carries.</summary>
    public static IReadOnlyList<Type> Carried() =>
    [
        .. typeof(Lantern).GetCustomAttributes(inherit: false).OfType<IAuthorizeData>().Select(static a => a.GetType()),
        .. typeof(Lantern).GetMethod(nameof(Lantern.Light))!.GetCustomAttributes(inherit: false).OfType<IAuthorizeData>().Select(static a => a.GetType()),
        .. typeof(Lantern).GetProperty(nameof(Lantern.Oil))!.GetCustomAttributes(inherit: false).OfType<IAuthorizeData>().Select(static a => a.GetType()),
    ];
}
