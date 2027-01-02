namespace Rask.WebPush;

// Configuration for the sender, supplied via AddRaskWebPush. The same VAPID key pair and contact
// subject are used for every message.
/// <summary>
///     Configures the push sender, through <c>AddRaskWebPush</c>. One VAPID pair and one contact address
///     serve every message the app sends.
/// </summary>
/// <settings section="Rask:Push" page="webpush" says="the key pair of push notifications" />
public sealed class PushOptions
{
    /// <summary>
    ///     The application-server key pair — required. Generate it once with
    ///     <see cref="Rask.WebPush.VapidKeys.Generate" /> and load it from configuration or secrets;
    ///     generating a fresh pair at startup would unsubscribe every user on every deploy.
    /// </summary>
    public VapidKeys? VapidKeys { get; set; }

    /// <summary>
    ///     How a push service reaches you if your traffic causes it problems — required, and it must be a
    ///     <c>mailto:</c> address or an <c>https:</c> URL. Point it at something a person actually reads:
    ///     the alternative to being contacted is being blocked.
    /// </summary>
    public string? Subject { get; set; }

    /// <summary>
    ///     How long a push service holds a message for an offline device when the message itself sets no
    ///     TTL. Defaults to 12 hours.
    /// </summary>
    public TimeSpan DefaultLifetime { get; set; } = TimeSpan.FromHours(12);

    /// <summary>
    ///     How long one send waits on a push service before it is given up on. Ten seconds by default: a
    ///     push service answers in well under one, and a stored endpoint that accepts the connection and
    ///     never answers would otherwise hold every broadcast for the HTTP client's hundred.
    /// </summary>
    public TimeSpan SendTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     The most subscriptions the table holds for visitors who are not signed in. The subscribe endpoint
    ///     is open to anyone and every new endpoint is a row in the app's own database, so past this a
    ///     signed-out subscribe answers 429. A signed-in user's subscriptions are not counted.
    /// </summary>
    public int MaxAnonymousSubscribers { get; set; } = 10_000;

    /// <summary>
    ///     Whether subscribing needs a signed-in user. Off by default — a visitor can ask for notifications
    ///     before having an account. Turn it on in an app that only ever pushes to its users: the subscribe
    ///     endpoint then answers 401 to anyone else and no anonymous row is ever written.
    /// </summary>
    public bool RequireUser { get; set; }

    /// <summary>
    ///     Throws if these options cannot send. Called once when the sender is resolved, so a
    ///     misconfiguration fails at startup rather than on the first notification nobody receives.
    /// </summary>
    /// <exception cref="InvalidOperationException">The keys are missing, the subject is missing or is
    ///     neither <c>mailto:</c> nor <c>https:</c>, or the TTL is negative.</exception>
    public void Validate()
    {
        if (VapidKeys is null || string.IsNullOrEmpty(VapidKeys.PublicKey) || string.IsNullOrEmpty(VapidKeys.PrivateKey))
            throw new InvalidOperationException(
                "PushOptions.VapidKeys must be set. Generate a pair once with VapidKeys.Generate() and store it.");

        if (string.IsNullOrEmpty(Subject))
            throw new InvalidOperationException(
                "PushOptions.Subject must be set to a 'mailto:' address or an 'https:' URL.");

        if (!Subject.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) &&
            !Subject.StartsWith("https:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"PushOptions.Subject must start with 'mailto:' or 'https:' (was '{Subject}').");

        if (DefaultLifetime < TimeSpan.Zero)
            throw new InvalidOperationException("PushOptions.DefaultLifetime cannot be negative.");

        if (SendTimeout <= TimeSpan.Zero)
            throw new InvalidOperationException("PushOptions.SendTimeout must be positive.");

        if (MaxAnonymousSubscribers < 0)
            throw new InvalidOperationException("PushOptions.MaxAnonymousSubscribers cannot be negative.");
    }
}
