namespace Rask.Mailing;

/// <summary>The timing steps on an injected <see cref="IMail" />, worded as on <see cref="Mail" />.</summary>
public static class MailExtensions
{
    extension(IMail mail)
    {
        /// <summary>Queues <paramref name="email" /> to go out as soon as the processor next polls.</summary>
        public Sending Send(Mail.Message email, CancellationToken cancellationToken = default) =>
#pragma warning disable CA2208 // CA2208 cannot see a C# 14 extension receiver
            new(mail ?? throw new ArgumentNullException(nameof(mail)), email, null, null, cancellationToken);
#pragma warning restore CA2208

        /// <summary>Queues <paramref name="email" /> to <paramref name="to" />: <c>mail.Send(Mail.To(a), new WelcomeMail(user))</c>.</summary>
        public Sending Send(Mail.Envelope to, Mail email, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(to);
            ArgumentNullException.ThrowIfNull(email);
#pragma warning disable CA2208 // CA2208 cannot see a C# 14 extension receiver
            return new(mail ?? throw new ArgumentNullException(nameof(mail)), to.Write(email), null, null, cancellationToken);
#pragma warning restore CA2208
        }
    }
}
