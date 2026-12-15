namespace Rask.Mailing;

public abstract partial class Mail
{
    /// <summary>Who a mail goes to: <c>Mail.To(a).Cc(b).Send(new WelcomeMail(user))</c>.</summary>
    public sealed class Envelope
    {
        private readonly Mail.Message _message;

        internal Envelope(Mail.Message message) => _message = message;

        /// <summary>Adds another <c>To</c> recipient.</summary>
        /// <param name="address">The recipient's address.</param>
        /// <param name="name">The recipient's display name.</param>
        /// <returns>This envelope.</returns>
        public Envelope AndTo(string address, string? name = null)
        {
            _message.AndTo(address, name);
            return this;
        }

        /// <summary>Adds a <c>Cc</c> recipient.</summary>
        /// <param name="address">The recipient's address.</param>
        /// <param name="name">The recipient's display name.</param>
        /// <returns>This envelope.</returns>
        public Envelope Cc(string address, string? name = null)
        {
            _message.Cc(address, name);
            return this;
        }

        /// <summary>Adds a <c>Bcc</c> recipient.</summary>
        /// <param name="address">The recipient's address.</param>
        /// <param name="name">The recipient's display name.</param>
        /// <returns>This envelope.</returns>
        public Envelope Bcc(string address, string? name = null)
        {
            _message.Bcc(address, name);
            return this;
        }

        /// <summary>Sets the <c>Reply-To</c> address.</summary>
        /// <param name="address">The address replies go to.</param>
        /// <param name="name">Its display name.</param>
        /// <returns>This envelope.</returns>
        public Envelope ReplyTo(string address, string? name = null)
        {
            _message.ReplyTo(address, name);
            return this;
        }

        /// <summary>Overrides the sender (otherwise <see cref="MailOptions.From" /> is used).</summary>
        /// <param name="address">The sender's address.</param>
        /// <param name="name">The sender's display name.</param>
        /// <returns>This envelope.</returns>
        public Envelope From(string address, string? name = null)
        {
            _message.From(address, name);
            return this;
        }

        /// <summary>Queues <paramref name="mail" /> to these recipients: <c>await Mail.To(a).Send(new WelcomeMail(user))</c>.</summary>
        /// <param name="mail">The mail to send.</param>
        /// <param name="cancellationToken">Cancels the queueing.</param>
        /// <returns>The send, still to be awaited — <c>.In(24.Hours)</c> and <c>.At(moment)</c> time it.</returns>
#pragma warning disable S3218 // Mail.To(a).Send(mail) beside Mail.Send(message) is the point: both queue, one a mail, one a message
        public Sending Send(Mail mail, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(mail);
            return Mail.Send(Write(mail), cancellationToken);
        }
#pragma warning restore S3218

        // The message this envelope and the mail make together.
        internal Mail.Message Write(Mail mail) => mail.Into(_message);
    }
}
