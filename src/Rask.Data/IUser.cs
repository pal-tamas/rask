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
