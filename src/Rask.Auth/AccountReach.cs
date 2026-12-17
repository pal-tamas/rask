namespace Rask.Auth;

/// <summary>
/// Why Rask.Auth reads an account of any tenant: the only reasons it may. Each is a read that has to find the account
/// before its tenant is known, or one keyed by something only that account's holder has.
/// </summary>
internal enum AccountReach
{
    /// <summary>Sign-in, by the name and password or the passkey it was handed: it finds the account, and the account says its tenant.</summary>
    SignIn,

    /// <summary>A session resumed or revalidated by its id: the cookie's session row names its account.</summary>
    Session,

    /// <summary>A reset or confirmation link: its token, mailed to the account's address, proves the holder.</summary>
    EmailedLink,

    /// <summary>A reset asked for by address: the link goes to that address, and the answer is the same either way.</summary>
    ResetRequest,

    /// <summary>
    /// The signed-in user's own account, by the id their principal carries — an administrator of no tenant acting in one
    /// included — or the user a job recorded as its principal.
    /// </summary>
    OwnAccount,
}
