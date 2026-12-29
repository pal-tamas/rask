namespace Rask.Data;

/// <summary>
///     Accounts and signing in. Your own <c>User</c> is the account: say <c>IUser</c> on it and the build adds the address, the password
///     and the roles, and the calls that sign somebody in and out.
/// </summary>
/// <remarks>
///     <para>
///         <c>rask new</c> writes the user and the pages for signing in, registering and a forgotten password into your app: change them as
///         any page. The first account to register is the administrator, and needs the token the app writes to its log.
///     </para>
///     <list type="table">
///         <listheader><term>Call</term><description>What it does</description></listheader>
///         <item><term><c>User.Register(email, password)</c></term><description>makes an account and signs it in</description></item>
///         <item><term><c>User.SignIn(email, password)</c></term><description>signs in, or says why not in <c>Error</c></description></item>
///         <item><term><c>User.SignOut()</c></term><description>ends this session</description></item>
///         <item><term><c>User.SignOutOtherDevices()</c>, <c>SignOutEverywhere()</c></term><description>ends the others, or all of them</description></item>
///         <item><term><c>User.Create(request)</c>, <c>Update</c>, <c>Delete</c></term><description>an administrator's: an account for somebody else</description></item>
///         <item><term><c>u.GrantRole(Role.Admin)</c>, <c>RevokeRole</c></term><description>inside <c>User.Update(id, u => …)</c></description></item>
///         <item><term><c>User.Current</c></term><description>the signed-in user's row: <see cref="Current" /></description></item>
///     </list>
///     <para><b>What is taken care of</b></para>
///     <para>
///         Passwords are stored as hashes. Guessing is slowed down, and an answer does not tell whether an address has an account. A
///         session is a row, so ending one is heard on the open page too, at its next event. An app whose accounts are handed out sets
///         <c>Rask:Auth:Registration</c> to <c>Closed</c>.
///     </para>
///     <para><b>Mails that ask back</b></para>
///     <para>
///         Registering sends a link that confirms the address, and <c>/forgot-password</c> one that sets a new password and ends every
///         session. Both go through the app's <see href="https://rask.sh/docs/guides/mail/">mail</see>. An account signs in unconfirmed
///         unless <c>Rask:Auth:RequireConfirmedEmail</c> says no; set up the mail server first.
///     </para>
///     <para><b>Passkeys</b></para>
///     <para>
///         <c>User.AddPasskey("Laptop")</c> on a page for somebody signed in, and <c>User.SignInWithPasskey()</c> on the sign-in page, each
///         from a button: a browser asks for a passkey only after a press. In production name the domain once and for all in
///         <c>Rask:Auth:PasskeyRelyingPartyId</c>, for a changed one makes every passkey useless.
///     </para>
///     <para><b>Accounts you bring along</b></para>
///     <para>
///         Hashes made by bcrypt or by ASP.NET Core Identity go on working, and each becomes one of today's when its owner next signs in.
///         A token that you hand out yourself, an API key or an invitation, is a <c>SecretToken</c>: <c>Create()</c> gives its text once,
///         and the database keeps the hash.
///     </para>
///     <para>
///         How an open page knows its user, and signing in by a token of your own:
///         <see href="https://rask.sh/docs/guides/live-user/">who a live page belongs to</see>.
///     </para>
///     <code source="AuthUserGate.cs">Sign in and see another part of the page: https://rask.sh/docs/guides/authentication/</code>
///     <code source="AuthAuthorize.cs">The same, said with Authorize: https://rask.sh/docs/guides/authentication/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         Leaving <c>Rask:Auth:PublicOrigin</c> unset in production. The links in the mails are made from it, never from what a request
///         says of itself.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.AspNetCore.Authorization;
///
/// public sealed partial record DisplayName(string Value) : Text(Value, MaxLength: 100);
///
/// public sealed partial class User : Aggregate<UserId>, IUser
/// {
///     public DisplayName? Name { get; private set; }
///
///     public void Rename(DisplayName name) => Name = name;
/// }
///
/// [AllowAnonymous, Guest, Route("/login")]
/// public sealed partial class LoginPage : Component
/// {
///     private readonly Credentials _model = new();
///     private bool _refused;
///
///     [QueryParam] public string? ReturnUrl { get; set; }
///
///     protected override Component? Render() =>
///         Form.Model(_model).OnSubmit(SignIn)[
///             Input.Bind(() => _model.Email).Type(InputType.Email),
///             Input.Bind(() => _model.Password).Type(InputType.Password),
///             Button.Type(ButtonType.Submit)["Sign in"],
///             _refused ? P["Wrong address or password."] : null
///         ];
///
///     private async Task SignIn(Credentials c)
///     {
///         var result = await User.SignIn(c.Email, c.Password, returnUrl: ReturnUrl);
///         _refused = result.Error is not AuthError.None;
///     }
///
///     private sealed class Credentials
///     {
///         public string Email { get; set; } = "";
///         public string Password { get; set; } = "";
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="authentication" title="Accounts and signing in" group="Auth" order="1" description="Accounts are your own User: register, sign in, sessions, passkeys, roles and a forgotten password, with the calls that Rask makes from one word." steps="none" search="Authentication in .NET: accounts, sessions, passkeys" />
public interface IUser;
