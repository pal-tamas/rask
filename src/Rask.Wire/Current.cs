namespace Rask;

/// <summary>
///     Who the work in flight is for, from anywhere and with nothing injected: the signed-in user, their claims, the services and the
///     moment it should stop.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Write</term><description>You get</description></listheader>
///         <item><term><c>User.Current</c></term><description>the user's row, or <see langword="null" /> for nobody; it is no query</description></item>
///         <item><term><c>User.Current?.Id</c></term><description>their id</description></item>
///         <item><term><c>Current.IsInRole("admin")</c>, <c>Current.Claim(type)</c></term><description>what the sign-in says of them</description></item>
///         <item><term><c>Current.Service&lt;T>()</c></term><description>a service of this event, request or job</description></item>
///         <item><term><c>Current.Cancellation</c></term><description>stops when the page is left, the request ends or the app closes; Rask's own calls listen to it already</description></item>
///         <item><term><c>Clock.Now</c>, <c>Clock.Today</c></term><description>the moment and the day; a test sets them</description></item>
///     </list>
///     <para>It is the same on a page, in an endpoint and in a job, which runs as the user who enqueued it.</para>
///     <para>
///         The row is kept for at most a minute, and a save of the user drops it. <c>User.Current</c> throws when the signed-in user's row is gone. Where
///         users have numbers, the claim <c>NameIdentifier</c> holds the number as text.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Hiding a button and taking that for a rule. Who may do something is said where it is done, with <c>[Authorize]</c> on the
///         aggregate's method; <c>IsInRole</c> only decides what a page draws.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record NoteText(string Value) : Text(Value, MaxLength: 500);
///
/// public sealed partial class User : Aggregate<UserId>, IUser;
///
/// public sealed partial class Note : Aggregate<NoteId>
/// {
///     public NoteText Text { get; private set; }
///     public BelongsTo<User> Author { get; private set; }
///
///     public static Task<Note> Create(NoteText text) =>
///         Create<Note>(() => new Note { Text = text, Author = User.Current!.Id });
/// }
///
/// public sealed partial class Greeting : Component
/// {
///     protected override Component? Render() =>
///         User.Current is { } me ? P[$"Signed in as {me.Email}."] : A.Href("/login")["Sign in"];
/// }
///     ]]></code>
///     <para>A call that is not Rask's stops with the page when you hand it the token:</para>
///     <code><![CDATA[
/// var rates = await new HttpClient().GetStringAsync("https://example.com/rates", Current.Cancellation);
///     ]]></code>
/// </example>
/// <page address="current" title="The current user" group="Data" order="19" steps="none" members="Current" search="The current user and tenant in .NET, from anywhere" />
public static class Current
{
    /// <summary>
    ///     The cancellation of the work in flight: cancelled when the component unmounts, the request is aborted,
    ///     the job's host stops or the handler times out. <see cref="CancellationToken.None" /> outside any work.
    /// </summary>
    public static CancellationToken Cancellation => Ambient.CancellationToken;

    /// <summary>
    ///     The <typeparamref name="T" /> of the work in flight, as its constructor would have been handed it — for a
    ///     component, whose constructor is the session's, to reach the event's own <c>DbContext</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         In a live event — a click, a submit, a navigation, a render the server pushes and the lifecycle hooks
    ///         they run — a scoped service is the event's own: the same instance for the whole event, awaits
    ///         included, and disposed when the event and the hooks it started are done. Keep it in a local, never a
    ///         field: the next event finds it disposed. The session's own services (its route, navigator, <c>IJSRuntime</c>, user, toaster,
    ///         language, query cache, tenant) are the session's, as they are to a service the event makes.
    ///         <code>
    ///         Button.OnClick(async () =&gt;
    ///         {
    ///             var db = Current.Service&lt;ShopDb&gt;();
    ///             db.Orders.Add(order);
    ///             await db.SaveChangesAsync();
    ///         })
    ///         </code>
    ///     </para>
    ///     <para>
    ///         In an HTTP request it is the request's; in a background job, the job's scope.
    ///     </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     No work is in flight — a constructor, a hosted service's own loop — or <typeparamref name="T" /> is not
    ///     registered.
    /// </exception>
    public static T Service<T>()
        where T : notnull =>
        Ambient.Require(
                $"Current.Service<{typeof(T).Name}>()",
                $"Inject {typeof(T).Name} in the constructor there, or open a scope (IServiceScopeFactory.CreateAsyncScope()) and resolve it from that.")
            .GetService(typeof(T)) is T service
            ? service
            : throw new InvalidOperationException($"No service for type '{typeof(T)}' has been registered.");
}
