using System.Security.Claims;

namespace Rask.Core.Authentication;

/// <summary>
///     Who a live page belongs to, asked again at every click. With accounts of Rask there is nothing to do; an app with a sign-in of its
///     own answers it here.
/// </summary>
/// <remarks>
///     <para>
///         A page stays open long after its request. So before a handler, a move to another page and a new connection the host asks whether
///         the user is still signed in, and with which rights. Accounts of Rask read the session's row; without an answer of yours a
///         sign-in of your own is believed until the page is loaded again, and the log says so.
///     </para>
///     <list type="table">
///         <listheader><term>Answer</term><description>The page</description></listheader>
///         <item><term>the same principal</term><description>goes on</description></item>
///         <item><term>one with other claims</term><description>is drawn again under them, and keeps what was typed</description></item>
///         <item><term><c>null</c>, or somebody else</term><description>goes to the sign-in page, with the way back</description></item>
///     </list>
///     <para>
///         Another tab may sign in or out meanwhile. The page notices when the reader comes back to it, and belongs to whom the cookie
///         names now. In WebAssembly it asks the server the same way. A token's own end, its <c>exp</c>, is kept without asking.
///     </para>
///     <para><b>Signing in with a token of your own</b></para>
///     <para>
///         <c>Auth.SignInWithToken(token, returnUrl)</c> puts it in the cookie that <c>AddRaskCookieSession</c> names, where no script
///         reads it, and loads the page again. Your scheme reads the cookie for every request under the app's prefix, not for pages alone:
///         the live connection is one too. A sign-in page outside the app is named in <c>Rask:Server:SignInPath</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Working out in <c>OnMount</c> what somebody may do and keeping it in a field. The rights change while the page is open: read
///         <c>User.Current</c> or <c>Current.Principal</c> where you need it, or say it with <c>[Authorize]</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using System.Security.Claims;
/// using Rask.Core.Authentication;
///
/// public interface IStaff
/// {
///     Task<bool> Works(string? id, CancellationToken cancellationToken);
/// }
///
/// public sealed class StaffRevalidator(IStaff staff) : ISessionRevalidator
/// {
///     public async ValueTask<ClaimsPrincipal?> Revalidate(ClaimsPrincipal principal, CancellationToken cancellationToken = default) =>
///         await staff.Works(principal.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken) ? principal : null;
/// }
///     ]]></code>
///     <para>In <c>Program.cs</c>:</para>
///     <code lang="csharp">
/// builder.Services.AddSingleton&lt;ISessionRevalidator, StaffRevalidator&gt;();
/// builder.Services.AddRaskCookieSession(o => o.Name = "token");
///     </code>
/// </example>
/// <page address="live-user" title="Who a live page belongs to" group="Auth" order="3" steps="none" search="Sign-in of your own on live pages in ASP.NET Core" />
public interface ISessionRevalidator
{
    /// <summary>The principal as it stands now, or <see langword="null" /> when its session has ended.</summary>
    /// <param name="principal">
    /// The principal the session holds: the one its connection carried, or the one this last returned in its place.
    /// </param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>
    /// <paramref name="principal" /> itself when nothing changed; another principal for the same user when their claims
    /// did, which the session then acts under; <see langword="null" /> when they are no longer signed in, which sends
    /// the page to the sign-in page.
    /// </returns>
    ValueTask<ClaimsPrincipal?> Revalidate(ClaimsPrincipal principal, CancellationToken cancellationToken = default);
}
