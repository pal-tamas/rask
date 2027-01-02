using Microsoft.Extensions.DependencyInjection;
using Rask.Core;

namespace Rask.Mailing;

/// <summary>
///     A mail is a class with a subject and a body, the body written like a page. Sending takes no time: the app's own
///     database keeps it until the mail server has it.
/// </summary>
/// <remarks>
///     <para>
///         Mails go out a few seconds later. When the server refuses one or is down, it is tried again, ten times unless
///         <c>Rask:Mail:MaxAttempts</c> says otherwise, and then stays on the dashboard. Sent inside <c>Db.Transaction</c>, a mail
///         goes out only when the transaction commits.
///     </para>
///     <list type="table">
///         <listheader><term>Write</term><description>For</description></listheader>
///         <item><term><c>Mail.To(a).AndTo(b).Cc(c).Bcc(d)</c></term><description>more readers</description></item>
///         <item><term><c>.ReplyTo(address)</c>, <c>.From(address)</c></term><description>another sender than the app's</description></item>
///         <item><term><c>.Send(mail).In(24.Hours)</c>, <c>.At(moment)</c></term><description>later</description></item>
///         <item><term><c>override Attachments</c></term><description>files, each an <see cref="EmailAttachment" /></description></item>
///         <item><term><c>override PlainText</c></term><description>the same in plain text, for readers that show no HTML</description></item>
///     </list>
///     <para><b>The mail server</b></para>
///     <para>
///         Without one nothing fails: a new app writes its mails to a folder, <c>mail-pickup</c>, where you open them. Say the server
///         in the environment of the deployed app and the sender in <c>appsettings.json</c>:
///     </para>
///     <code lang="json"><![CDATA[
/// {
///   "Rask": {
///     "Mail": {
///       "From": "hello@example.com",
///       "Smtp": { "Host": "smtp.example.com", "User": "hello@example.com" }
///     }
///   }
/// }
///     ]]></code>
///     <code lang="bash">Rask__Mail__Smtp__Password=…</code>
///     <para>
///         A mail is drawn when it is sent to the queue, so what it shows is as of that moment, also with <c>.In(24.Hours)</c>. The
///         connection to the server is encrypted, and one that offers no encryption is refused. To send through a provider's own
///         interface, register an <see cref="IMailSender" />.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Taking "sent" for "arrived once". A server that drops the line at the last moment may have the mail and get it again. Do
///         not count on a mail for what may happen only once; keep that in the database.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class WelcomeMail(string name) : Mail
/// {
///     protected override string Subject => "Welcome";
///
///     protected override Component Body() =>
///         Div[
///             H1[$"Welcome, {name}!"],
///             P["Thanks for signing up."]
///         ];
/// }
///     ]]></code>
///     <para>From a page, an endpoint or a job:</para>
///     <code><![CDATA[
/// await Mail.To("ada@example.com", "Ada").Send(new WelcomeMail("Ada"));
///     ]]></code>
/// </example>
/// <page address="mail" title="Mail" group="Backend services" order="4" members="Message" search="Send email from .NET: C# templates and a queue" />
public abstract partial class Mail : RaskMarkup
{
    internal sealed override bool IsWrittenInAComponentATestOrAMail => true;

    /// <summary>The subject line.</summary>
    protected abstract string Subject { get; }

    /// <summary>The body, built from the chain and rendered to HTML when the mail is sent.</summary>
    /// <returns>The component the body renders.</returns>
    protected abstract new Component Body();

    /// <summary>An optional <c>text/plain</c> alternative to the HTML body.</summary>
    protected virtual string? PlainText => null;

    /// <summary>The files attached to the mail; none unless overridden.</summary>
    protected virtual IReadOnlyList<EmailAttachment> Attachments => [];

    /// <summary>Begins a send to <paramref name="address" />: <c>Mail.To(user.Email).Send(new WelcomeMail(user))</c>.</summary>
    /// <param name="address">The recipient's address.</param>
    /// <param name="name">The recipient's display name.</param>
    /// <returns>The envelope; add recipients, then <see cref="Envelope.Send" /> the mail.</returns>
    public static Envelope To(string address, string? name = null) => new(Mail.Message.To(address, name));

    // The mail written into the envelope: rendered here, so what is queued holds only strings and bytes.
    internal Mail.Message Into(Mail.Message message)
    {
        message.Subject(Subject).Html(Body().ToHtml());
        if (PlainText is { } text)
        {
            message.PlainText(text);
        }

        foreach (var attachment in Attachments)
        {
            message.Attach(attachment.FileName, attachment.ContentType, attachment.Content);
        }

        return message;
    }

    /// <summary>Queues <paramref name="email" /> to go out as soon as the processor next polls.</summary>
    public static Sending Send(Mail.Message email, CancellationToken cancellationToken = default) =>
        new(null, email, null, null, cancellationToken);

    /// <summary>
    ///     Whether Rask.Mail is registered at all. For an operator surface that renders "off" rather than
    ///     failing — <c>Rask.Dashboard</c> does exactly that. An app should not branch on this: a call with
    ///     nothing registered throws and names the registration that fixes it.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static bool IsOn =>
        Faked.Value is not null || Ambient.Services?.GetService<IMail>() is not null;

    /// <summary>What <c>Mail.Fake()</c> put in the way of the real battery, for this test's flow alone.</summary>
    internal static readonly AsyncLocal<IMail?> Faked = new();

    internal static IMail Resolve()
    {
        if (Faked.Value is { } fake)
        {
            return fake;
        }

        return Ambient.Reach<IMail>("Mail", "Program.cs says c.Data.Off()", "AddRaskMail<AppDbContext>()");
    }
}
