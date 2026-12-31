namespace Rask.Core.Browser;

/// <summary>
///     The authenticator the reader chose already holds one of the credentials of
///     <see cref="PublicKeyCredentialCreationOptions.ExcludeCredentials" />: this device has a passkey for the account.
/// </summary>
public sealed class CredentialAlreadyRegisteredException : Exception
{
    /// <summary>What the browser half says, and this is told by: the browser's own words differ from one to the next.</summary>
    internal const string Said = "Rask: this authenticator already holds one of these credentials";

    /// <summary>The refusal, in Rask's words.</summary>
    public CredentialAlreadyRegisteredException()
        : base("This authenticator already holds one of these credentials.")
    {
    }

    /// <summary>The refusal, in words of your own.</summary>
    /// <param name="message">What it says.</param>
    public CredentialAlreadyRegisteredException(string message)
        : base(message)
    {
    }

    /// <summary>The refusal, over what the browser threw.</summary>
    /// <param name="message">What it says.</param>
    /// <param name="innerException">What the browser threw.</param>
    public CredentialAlreadyRegisteredException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
