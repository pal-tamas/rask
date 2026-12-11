namespace Rask.Testing;

public partial class RaskSite
{
    /// <summary>
    ///     A journey through the app, signed out: a browser context of its own, one page, named steps —
    ///     <c>await using var journey = await site.Journey("Checkout");</c>.
    /// </summary>
    /// <param name="name">The journey's name, which names the folder a failure is kept in: its test class's.</param>
    /// <returns>The journey, its page blank: <c>await journey.Page.GotoAsync("/orders")</c>.</returns>
    public async Task<Journey> Journey(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return await Testing.Journey.Start(await Context().ConfigureAwait(false), name).ConfigureAwait(false);
    }

    /// <summary>
    ///     A journey through the app signed in as <paramref name="user" />, from the shared sign-in
    ///     <see cref="SignedIn" /> keeps: <c>await using var journey = await site.Journey("Orders", site.Admin);</c>.
    /// </summary>
    /// <param name="name">The journey's name, which names the folder a failure is kept in: its test class's.</param>
    /// <param name="user">Who: an account's name, or <see cref="Admin" />.</param>
    /// <returns>The journey, its page blank.</returns>
    public async Task<Journey> Journey(string name, string user)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(user);
        var state = await StateOf(user, fresh: false).ConfigureAwait(false);
        return await Testing.Journey.Start(await Context(state).ConfigureAwait(false), name).ConfigureAwait(false);
    }
}
