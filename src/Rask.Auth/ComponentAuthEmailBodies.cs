
namespace Rask.Auth;

/// <summary>
///     The account emails as this package has always sent them: real Rask components, rendered to a
///     standalone HTML string.
/// </summary>
/// <remarks>
///     Registered ahead of <c>Rask.Auth.AuthEmailBodies</c>'s plain HTML, which says the same things.
/// </remarks>
internal sealed class ComponentAuthEmailBodies : IAuthEmailBodies
{
    /// <inheritdoc />
    public string Confirm(string link, string subject) =>
        AuthEmails.Confirm(link, subject).ToHtml();

    /// <inheritdoc />
    public string Reset(string link, string subject, TimeSpan lifetime) =>
        AuthEmails.Reset(link, subject, lifetime).ToHtml();

    /// <inheritdoc />
    public string AlreadyRegistered(string link, string subject) =>
        AuthEmails.AlreadyRegistered(link, subject).ToHtml();
}
