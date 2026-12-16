using MimeKit;

namespace Rask.Mailing;

public abstract partial class Mail
{
    /// <summary>
    /// An email written as HTML or plain text rather than markup — <c>Mail.Message.To(address)</c>. Start with
    /// <see cref="To(string, string?)"/>, chain recipients, a <see cref="Subject"/>, and a body — <see cref="Html(string)"/>
    /// or <see cref="PlainText(string)"/> — then hand it to <c>Mail.Send(message)</c>. An email whose body is markup is a
    /// <see cref="Mail"/> of its own: <c>await Mail.To(address).Send(new WelcomeMail(user))</c>. It holds only strings and
    /// bytes, so it serializes to a <see cref="QueuedMail"/> row trivially.
    /// </summary>
    public sealed class Message
    {
        private readonly List<EmailAddress> _to = [];
        private readonly List<EmailAddress> _cc = [];
        private readonly List<EmailAddress> _bcc = [];
        private readonly List<EmailAttachment> _attachments = [];

        private Message() { }

        /// <summary>Begins a new email addressed to <paramref name="address"/>.</summary>
#pragma warning disable S3218 // Mail.Message.To beside Mail.To is the point: each begins its own kind of email
        public static Message To(string address, string? name = null)
        {
            var email = new Message();
            email._to.Add(MakeAddress(address, name));
            return email;
        }
#pragma warning restore S3218

        /// <summary>Adds another <c>To</c> recipient.</summary>
        public Message AndTo(string address, string? name = null)
        {
            _to.Add(MakeAddress(address, name));
            return this;
        }

        /// <summary>Adds a <c>Cc</c> recipient.</summary>
        public Message Cc(string address, string? name = null)
        {
            _cc.Add(MakeAddress(address, name));
            return this;
        }

        /// <summary>Adds a <c>Bcc</c> recipient.</summary>
        public Message Bcc(string address, string? name = null)
        {
            _bcc.Add(MakeAddress(address, name));
            return this;
        }

        /// <summary>Sets the <c>Reply-To</c> address.</summary>
        public Message ReplyTo(string address, string? name = null)
        {
            ReplyToAddress = MakeAddress(address, name);
            return this;
        }

        /// <summary>Overrides the sender for this message (otherwise <see cref="MailOptions.From"/> is used).</summary>
        public Message From(string address, string? name = null)
        {
            FromAddress = MakeAddress(address, name);
            return this;
        }

        // Validate the address up front with the same parser the sender uses, so a malformed address is rejected at
        // the call site rather than dead-lettering after MaxAttempts of backoff.
        private static EmailAddress MakeAddress(string address, string? name)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(address);
            if (!MailboxAddress.TryParse(address, out _))
            {
                throw new ArgumentException($"'{address}' is not a valid email address.", nameof(address));
            }

            return new EmailAddress(address, name);
        }

        /// <summary>Sets the subject line.</summary>
        public Message Subject(string subject)
        {
            SubjectText = subject ?? throw new ArgumentNullException(nameof(subject));
            return this;
        }

        /// <summary>Sets the HTML body from a raw HTML string.</summary>
        /// <remarks>
        ///     Named for what it takes: a body written as markup is a <see cref="Mail"/> of its own, whose
        ///     <c>Body()</c> is a component; a message carries only HTML or plain text.
        /// </remarks>
        public Message Html(string html)
        {
            HtmlBody = html ?? throw new ArgumentNullException(nameof(html));
            return this;
        }

        /// <summary>Sets an optional <c>text/plain</c> alternative body.</summary>
        public Message PlainText(string text)
        {
            TextBody = text ?? throw new ArgumentNullException(nameof(text));
            return this;
        }

        /// <summary>Attaches a file.</summary>
        public Message Attach(string fileName, string contentType, byte[] content)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
            ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
            ArgumentNullException.ThrowIfNull(content);
            _attachments.Add(new EmailAttachment(fileName, contentType, content));
            return this;
        }

        internal IReadOnlyList<EmailAddress> ToRecipients => _to;
        internal IReadOnlyList<EmailAddress> CcRecipients => _cc;
        internal IReadOnlyList<EmailAddress> BccRecipients => _bcc;
        internal IReadOnlyList<EmailAttachment> Attachments => _attachments;
        internal EmailAddress? ReplyToAddress { get; private set; }
        internal EmailAddress? FromAddress { get; private set; }
        internal string? SubjectText { get; private set; }
        internal string? HtmlBody { get; private set; }
        internal string? TextBody { get; private set; }
    }
}
