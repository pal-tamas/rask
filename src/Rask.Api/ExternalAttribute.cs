namespace Rask.Api;

/// <summary>
///     Makes an <see cref="Api" /> class reachable from outside the app although its route is not under
///     <c>/external/</c>: the one explicit exception to the address rule, for an address a program outside already
///     calls and cannot change.
/// </summary>
/// <remarks>
///     <para>
///         Like an API under <c>/external/</c>, it answers anyone, and its own <c>[Authorize]</c> decides who is
///         served; without <c>[Authorize]</c> or an explicit <c>[AllowAnonymous]</c> the build warns (RASK270).
///     </para>
///     <code>
///     [Route("/api/auth"), External, AllowAnonymous]
///     public sealed class HansaSignIn(IBearerSignIn bearer) : Api
///     {
///         public string Name { get; set; } = "";
///         public string Password { get; set; } = "";
///
///         public Task&lt;string&gt; Create() => ...;   // the bearer token
///     }
///     </code>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ExternalAttribute : Attribute;
