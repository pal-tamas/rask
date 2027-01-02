using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     What a handler class's <c>[Authorize]</c> and <c>[AllowAnonymous]</c> say, read at compile time and by name — so a
///     job handler's declaration holds on the bell's work board — and RASK101, every authorization attribute nothing reads.
/// </summary>
internal static class AuthorizationAttributes
{
    /// <summary>RASK101: Authorization attribute is not read.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.AspNetCore.Authorization;
    ///
    /// public sealed record PurgeLogs : IJob;
    ///
    /// public sealed class PurgeLogsHandler : IJobHandler<PurgeLogs>
    /// {
    ///     [Authorize(Roles = "admin")]   // RASK101
    ///     public Task Handle(PurgeLogs job) => Task.CompletedTask;
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// using Microsoft.AspNetCore.Authorization;
    ///
    /// public sealed record PurgeLogs : IJob;
    ///
    /// [Authorize(Roles = "admin")]
    /// public sealed class PurgeLogsHandler : IJobHandler<PurgeLogs>
    /// {
    ///     public Task Handle(PurgeLogs job) => Task.CompletedTask;
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask101 = new(
        "RASK101",
        "Authorization attribute is not read",
        "'{0}' on '{1}' is ignored: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Who may read a job's work is read off its handler at compile time, by name: [Authorize] and "
                     + "[AllowAnonymous] on the handler class or a base class. "
                     + "An attribute that derives from AuthorizeAttribute or implements IAuthorizeData sets its roles "
                     + "and policy in code no generator can run, and one on the Handle method is never looked at — "
                     + "either would leave the handler open while reading as protected.",
        helpLinkUri: DiagnosticHelp.Link("RASK101"));

    internal const string NotReadable =
        "authorization is read at compile time, and only [Authorize] and [AllowAnonymous] themselves can be seen — "
        + "write [Authorize(...)] directly";

    private const string OnHandle = "authorization is read from the handler class, never from its Handle method — move it there";

    /// <summary>
    ///     What <paramref name="handler" />'s <c>[Authorize]</c> asks — its role sets and policies — or null when it carries
    ///     none, or carries <c>[AllowAnonymous]</c>, which is never checked.
    /// </summary>
    internal static (string[] RoleSets, string[] Policies)? Declared(INamedTypeSymbol handler)
    {
        var declared = Read(handler);
        return declared.Authorize && !declared.AllowAnonymous
            ? (declared.RoleSets.ToArray(), declared.Policies.ToArray())
            : null;
    }

    /// <summary>
    ///     RASK101's findings on <paramref name="handler" />: every authorization attribute nothing reads — a derived one on
    ///     the class or a base class, and anything at all on <c>Handle</c> — with where it is written.
    /// </summary>
    internal static IEnumerable<(string Attribute, string On, string Why, Location? Where)> Unread(
        INamedTypeSymbol handler, System.Threading.CancellationToken ct)
    {
        for (var current = handler; current is not null; current = current.BaseType)
        {
            foreach (var attribute in current.GetAttributes().Where(static a => IsUnread(a.AttributeClass)))
            {
                yield return (attribute.AttributeClass!.Name, current.Name, NotReadable, Written(attribute, handler, ct));
            }
        }

        for (var current = handler; current is not null; current = current.BaseType)
        {
            foreach (var handle in current.GetMembers("Handle").OfType<IMethodSymbol>())
            {
                foreach (var attribute in handle.GetAttributes().Where(static a => IsRead(a.AttributeClass) || IsUnread(a.AttributeClass)))
                {
                    yield return (attribute.AttributeClass!.Name, current.Name + ".Handle", OnHandle, Written(attribute, handler, ct));
                }
            }
        }
    }

    /// <summary>Whether <paramref name="attribute" /> is <c>[Authorize]</c> or <c>[AllowAnonymous]</c> itself.</summary>
    internal static bool IsRead(INamedTypeSymbol? attribute) =>
        attribute?.Name is "AuthorizeAttribute" or "AllowAnonymousAttribute";

    /// <summary>
    ///     What <see cref="Read" /> walks straight past: an attribute that is not <c>[Authorize]</c> itself but derives from
    ///     it, or implements <c>IAuthorizeData</c>. Its roles are set in a constructor, which nothing here can run (RASK101).
    ///     A derived <c>[AllowAnonymous]</c> is left alone — ignoring that one fails closed.
    /// </summary>
    internal static bool IsUnread(INamedTypeSymbol? attribute)
    {
        if (attribute is null || IsRead(attribute))
        {
            return false;
        }

        for (var current = attribute.BaseType; current is not null; current = current.BaseType)
        {
            if (current.Name is "AuthorizeAttribute")
            {
                return true;
            }
        }

        return attribute.AllInterfaces.Any(static i => i.Name is "IAuthorizeData");
    }

    // Matched by name so this generator needs no reference to ASP.NET. Roles is read as well as Policy because dropping it
    // silently would leave an author believing [Authorize(Roles = "admin")] was enforced when nothing checked it.
    //
    // EVERY attribute is kept, the type's own and its base types': ASP.NET requires all of them to pass, and a page does
    // (RouteAuthorizationGuard). Keeping only the last one checked [Authorize(Policy = "billing")] and quietly dropped the
    // [Authorize(Policy = "members")] above it (#1178).
    private static (List<string> Policies, List<string> RoleSets, bool AllowAnonymous, bool Authorize) Read(INamedTypeSymbol? handler)
    {
        var policies = new List<string>();
        var roleSets = new List<string>();
        var anonymous = false;
        var authorize = false;

        for (var current = handler; current is not null; current = current.BaseType)
        {
            foreach (var attribute in current.GetAttributes())
            {
                switch (attribute.AttributeClass?.Name)
                {
                    case "AllowAnonymousAttribute":
                        anonymous = true;
                        break;

                    case "AuthorizeAttribute":
                        authorize = true;
                        Asked(attribute, policies, roleSets);
                        break;
                }
            }
        }

        return (policies, roleSets, anonymous, authorize);
    }

    private static void Asked(AttributeData attribute, List<string> policies, List<string> roleSets)
    {
        if (attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string { Length: > 0 } positional)
        {
            policies.Add(positional);
        }

        foreach (var named in attribute.NamedArguments)
        {
            if (named.Key is "Policy" && named.Value.Value is string { Length: > 0 } p)
            {
                policies.Add(p);
            }
            else if (named.Key is "Roles" && named.Value.Value is string { Length: > 0 } r)
            {
                roleSets.Add(r);
            }
        }
    }

    // Where the attribute is written; the handler itself when a base class in another assembly carries it.
    private static Location? Written(AttributeData attribute, INamedTypeSymbol handler, System.Threading.CancellationToken ct) =>
        attribute.ApplicationSyntaxReference?.GetSyntax(ct).GetLocation() ?? handler.Locations.FirstOrDefault(static l => l.IsInSource);
}
