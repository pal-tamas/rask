using Microsoft.Extensions.DependencyInjection;
using Rask.Core;

namespace Rask.Mailing;

/// <summary>
///     An email the app sends, and the app's outgoing mail, with nothing injected — from a handler, a render, a
///     request, a job:
/// </summary>
/// <remarks>
///     <code>
///     public sealed partial class OrderReceiptMail(Order order) : Mail
///     {
///         protected override string Subject => $"Order #{order.Number}";
///         protected override Component Body() => OrderReceipt.Order(order.Id).Lines(order.Lines.Count);
///     }
///
///     await Mail.To(customer.Email).Send(new OrderReceiptMail(order));
///     await Mail.To(user.Email).Send(new ReminderMail(user)).In(24.Hours);
///     await Mail.Send(Mail.Message.To(user.Email).Subject("Hi").PlainText("…"));   // no markup
///     </code>
///     <para>
///         Markup is written in a component, a test or a mail: a mail derives from this class and is declared
///         <c>partial</c>, as a component is, so its <see cref="Body" /> names the app's components by their chain.
///     </para>
///     <para>
///         Each send reaches the <see cref="IMail" /> of the work it runs in and is cancelled with that work.
///         Outside any — a hosted service, a timer started at boot — it throws; inject <see cref="IMail" />
///         there instead.
///     </para>
/// </remarks>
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
