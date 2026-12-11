using System.Globalization;

namespace Rask.Auth;

/// <summary>
/// What an account's name and password are refused with, in the reader's language — the strings catalog's
/// <c>RaskString.Account…</c> keys, which Rask.Auth puts here as it registers (this package does not reference Rask.Core);
/// the English without it.
/// </summary>
/// <remarks>
/// Said by every way an account is made or changed — registering, <see cref="Accounts" />, and the user's generated
/// <c>User.Create</c> / <c>User.Update</c> — so a form shows the same sentence under its field whichever one it called.
/// </remarks>
internal static class AccountSentences
{
    /// <summary>What a name another account holds says: the catalog's English.</summary>
    internal const string NameTakenMessage = "Another account already signs in with this name.";

    /// <summary>What an address another account holds says: the catalog's English.</summary>
    internal const string EmailTakenMessage = "Another account already signs in with this email address.";

    /// <summary>What something that is no address says: the catalog's English.</summary>
    internal const string EmailInvalidMessage = "Enter a valid email address.";

    /// <summary>What a blank or too long sign-in name says. <c>{0}</c> is the longest it may be.</summary>
    internal const string NameLengthMessage = "A name is 1 to {0} characters.";

    /// <summary>What a too short password says. <c>{0}</c> is the fewest characters it may have.</summary>
    internal const string PasswordTooShortMessage = "Passwords must be at least {0} characters.";

    /// <summary>What a password too long for bcrypt says. <c>{0}</c> is the most bytes it may have.</summary>
    internal const string PasswordTooLongMessage = "Passwords must be at most {0} bytes.";

    internal static Func<string> NameTaken { get; set; } = static () => NameTakenMessage;

    internal static Func<string> EmailTaken { get; set; } = static () => EmailTakenMessage;

    internal static Func<string> EmailInvalid { get; set; } = static () => EmailInvalidMessage;

    internal static Func<int, string> NameLength { get; set; } = static max => English(NameLengthMessage, max);

    internal static Func<int, string> PasswordTooShort { get; set; } = static min => English(PasswordTooShortMessage, min);

    internal static Func<int, string> PasswordTooLong { get; set; } = static max => English(PasswordTooLongMessage, max);

    private static string English(string text, int value) => string.Format(CultureInfo.InvariantCulture, text, value);
}
