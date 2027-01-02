using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators;

public sealed partial class QuerySiteGenerator
{
    /// <summary>
    ///     What a query's read may reach from a library and still answer the same for every session of a tenant: the
    ///     BCL, EF Core and Rask's data and value types — less whatever says who the user is, what time it is, or makes up
    ///     a value of its own. Anything else a read reaches without a body to read through is not proven, and the query
    ///     stays the session's own.
    /// </summary>
    private static class TenantWide
    {
        // Namespaces a library member may come from: nothing in them knows the session but what is named below.
        private static readonly string[] Libraries = ["System", "Microsoft.EntityFrameworkCore", "Rask.Data", "Rask.Values"];

        // Namespaces whose every member is about the user, the request, the outside world or chance.
        private static readonly string[] Refused =
        [
            "System.Security", "System.Net", "System.IO", "System.Web", "Microsoft.AspNetCore",
            "Microsoft.Extensions",
        ];

        // Rask's own namespaces of the session, the request and the user — refused only in Rask's own assemblies, so an
        // app whose namespace happens to start the same (Rask.Server.Fleet) keeps its own members.
        private static readonly string[] RefusedRask = ["Rask.Core", "Rask.Auth", "Rask.Server"];

        // The assemblies those namespaces ship in.
        private static readonly string[] RaskAssemblies = ["Rask.Core", "Rask.Auth", "Rask.Auth.Client", "Rask.Server"];

        // Types whose every member says who the work is for, what time it is, or hands out a new value each time.
        private static readonly string[] RefusedTypes =
        [
            "System.Random", "System.TimeProvider", "System.IServiceProvider", "System.Threading.Thread",
            "System.Threading.AsyncLocal`1", "System.Threading.ThreadLocal`1", "System.Environment",
            "System.Diagnostics.Process", "Rask.Clock", "Rask.WallClock", "Rask.Ambient", "Rask.Uuid", "Rask.ScopeUser",
            "Rask.PrincipalAccess", "Rask.ClaimsPrincipalSource", "Rask.Data.CurrentUser",
            "Rask.Data.CurrentAuthorization",
        ];

        // Single members of an otherwise plain type that read the clock or make up a value.
        private static readonly string[] RefusedMembers =
        [
            "System.DateTime.Now", "System.DateTime.UtcNow", "System.DateTime.Today", "System.DateTimeOffset.Now",
            "System.DateTimeOffset.UtcNow", "System.Guid.NewGuid", "System.Guid.CreateVersion7", "Rask.Data.CurrentRows.User",
            "Rask.Data.CurrentRows.WorkFor",
        ];

        /// <summary>
        ///     Whether <paramref name="member" /> — from a library, or the app's own — says who the user is, reads the
        ///     clock, or makes up a value: a read that reaches it is not the tenant's alone.
        /// </summary>
        internal static bool IsRefused(ISymbol member)
        {
            var owner = Outermost(member);
            if (owner is null)
            {
                return false;
            }

            var ns = owner.ContainingNamespace?.ToDisplayString() ?? "";
            if (Refused.Any(refused => Within(ns, refused)) ||
                (RefusedRask.Any(refused => Within(ns, refused)) &&
                 RaskAssemblies.Contains(owner.ContainingAssembly?.Name, System.StringComparer.Ordinal)))
            {
                return true;
            }

            for (var type = member as INamedTypeSymbol ?? member.ContainingType; type is not null; type = type.ContainingType)
            {
                if (RefusedTypes.Contains(MetadataName(type.OriginalDefinition), System.StringComparer.Ordinal))
                {
                    return true;
                }
            }

            // A property is named as code names it, not by its accessor.
            var named = member is IMethodSymbol { AssociatedSymbol: { } associated } ? associated.Name : member.Name;
            return RefusedMembers.Contains(MetadataName(owner) + "." + named, System.StringComparer.Ordinal) ||

                   // Current is the session's: its services and principal. Only its cancellation is the work's.
                   (string.Equals(MetadataName(owner), "Rask.Current", System.StringComparison.Ordinal) &&
                    !string.Equals(named, "Cancellation", System.StringComparison.Ordinal));
        }

        /// <summary>Whether a library's <paramref name="member" /> answers alike for every session of a tenant.</summary>
        internal static bool IsLibrarySafe(ISymbol member)
        {
            if (IsRefused(member) || Outermost(member) is not { } owner)
            {
                return false;
            }

            var ns = owner.ContainingNamespace?.ToDisplayString() ?? "";

            // Rask's root namespace holds its plain values (RowPage, Format, Decimals) beside the session's own, which
            // IsRefused names.
            return string.Equals(ns, "Rask", System.StringComparison.Ordinal) || Libraries.Any(library => Within(ns, library));
        }

        /// <summary>Whether <paramref name="type" /> is the app's tenant: its <c>Current</c> is the tenant's own row.</summary>
        internal static bool IsTenant(ITypeSymbol? type) =>
            type is not null && type.AllInterfaces.Any(static i =>
                string.Equals(i.Name, "ITenant", System.StringComparison.Ordinal) &&
                string.Equals(i.ContainingNamespace?.ToDisplayString(), "Rask.Data", System.StringComparison.Ordinal));

        // The type a member's namespace is read off: the outermost type that holds it (an extension block's class).
        private static INamedTypeSymbol? Outermost(ISymbol member)
        {
            var type = member as INamedTypeSymbol ?? member.ContainingType;
            while (type?.ContainingType is { } outer)
            {
                type = outer;
            }

            return type;
        }

        private static string MetadataName(INamedTypeSymbol type)
        {
            var ns = type.ContainingNamespace is { IsGlobalNamespace: false } holder ? holder.ToDisplayString() + "." : "";
            var outer = type.ContainingType is { } containing ? MetadataName(containing) + "+" : ns;
            return outer + type.MetadataName;
        }

        private static bool Within(string ns, string root) =>
            string.Equals(ns, root, System.StringComparison.Ordinal) || ns.StartsWith(root + ".", System.StringComparison.Ordinal);
    }
}
