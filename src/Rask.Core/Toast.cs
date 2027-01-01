using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Messaging;

namespace Rask.Core;

/// <summary>
///     A short message to whoever uses the app, said from anywhere: a handler, a save, a job's page. Nothing is injected and nothing
///     is placed on the page.
/// </summary>
/// <remarks>
///     <para>
///         It belongs to the visit and not to the page, so one said just before going to another page is shown there. Rask draws it plainly at the
///         bottom of the page; an app that draws with Rask.Ui writes <c>Ui.Toaster</c> once in its layout, and says there where toasts stand and for how long:
///         <c>Ui.Toaster.Position(Ui.ToasterPosition.TopCenter).Timeout(8.Seconds)</c>.
///     </para>
///     <code source="BuiltInToastDemo.cs">https://rask.sh/docs/guides/toasts/</code>
///     <para><b>What the app says by itself</b></para>
///     <para>
///         A <see href="https://rask.sh/docs/guides/refusals/">refusal</see> that a handler lets through is a toast with its sentence, and a
///         handler that fails is one with a reference for the log. Neither is yours to write.
///     </para>
///     <code source="RefusedHandlerDemo.cs">https://rask.sh/docs/guides/toasts/</code>
///     <para><b>A look of your own</b></para>
///     <para>Place a <c>ToastOutlet</c> in the layout: it draws every toast from then on.</para>
///     <code><![CDATA[
/// public sealed partial class Layout : Component
/// {
///     protected override Component? Render() =>
///     [
///         Router,
///         ToastOutlet.Template((messages, dismiss) => Div.Class("notices")[
///             messages.Select(m => P.Key(m.Id)[m.Message, Button.OnClick(() => dismiss(m.Id))["Close"]])
///         ])
///     ];
/// }
///     ]]></code>
///     <para><b>In a test</b></para>
///     <code><![CDATA[
/// using var toasts = Toast.Fake();
/// Toast.Success("Saved");
/// toasts.Shown("Saved").Once();
///     ]]></code>
///     <para><b>The common mistake</b></para>
///     <para>
///         A toast for what the reader must not miss. It goes away by itself: an error in a form stands at its field, and what they have to
///         decide is a dialog.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// Toast.Success("Saved");
/// Toast.Success("Your order was placed").Heading("Order 42");
/// Toast.Info("Moved to the archive").Action("Undo", () => { });
/// Toast.Error("The printer does not answer").For(30.Seconds);
/// Toast.Error("No connection").UntilDismissed();
///     ]]></code>
/// </example>
/// <page address="toasts" title="Toasts" group="Frontend" order="10" search="Toast messages in a C# web app" members="Toast ShowingToast" />
public static class Toast
{
    /// <summary>Something went right: <c>Toast.Success("Saved")</c>.</summary>
    /// <param name="message">What to say.</param>
    public static ShowingToast Success(string message) => Show(ToastLevel.Success, message);

    /// <summary>Something worth knowing.</summary>
    /// <param name="message">What to say.</param>
    public static ShowingToast Info(string message) => Show(ToastLevel.Info, message);

    /// <summary>Something to watch out for.</summary>
    /// <param name="message">What to say.</param>
    public static ShowingToast Warning(string message) => Show(ToastLevel.Warning, message);

    /// <summary>Something went wrong: <c>Toast.Error("Couldn't reach the server")</c>.</summary>
    /// <param name="message">What to say.</param>
    public static ShowingToast Error(string message) => Show(ToastLevel.Error, message);

    /// <summary>News of no kind, with no icon: <c>Toast.Show("Sunday, 9 o'clock").Heading("Event created")</c>.</summary>
    /// <param name="message">What to say.</param>
    public static ShowingToast Show(string message) => Show(ToastLevel.Plain, message);

    /// <summary>
    ///     One toast for work that takes a while: it says <paramref name="loading" /> until <paramref name="work" /> ends, and then how it ended.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A failure is thrown on, so what comes after the call doesn't run, and it is logged as from any handler, with no second toast. A
    ///         <see href="https://rask.sh/docs/guides/refusals/">refusal</see> says its own sentence, where it says it always, in place of <c>error</c>.
    ///     </para>
    ///     <para>The work goes on when the reader leaves the page. The toast goes with the page, and the next one says nothing of it.</para>
    /// </remarks>
    /// <param name="work">The work, already begun: <c>Order.Create(request)</c>.</param>
    /// <param name="loading">What to say meanwhile.</param>
    /// <param name="success">What to say of what came of it.</param>
    /// <param name="error">What to say when it failed.</param>
    /// <returns>What came of the work.</returns>
    /// <example>
    ///     <code>
    /// var order = await Toast.Promise(Order.Create(request), "Creating the order…", o =&gt; $"Order {o.Number} is created", "The order was not created");
    ///     </code>
    /// </example>
    public static Task<T> Promise<T>(Task<T> work, string loading, Func<T, string> success, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Promise(work, loading, success, _ => error);
    }

    /// <inheritdoc cref="Promise{T}(Task{T}, string, Func{T, string}, string)" />
    public static async Task<T> Promise<T>(Task<T> work, string loading, Func<T, string> success, Func<Exception, string> error)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(success);
        ArgumentNullException.ThrowIfNull(error);
        var toast = Show(ToastLevel.Loading, loading);
        T made;
        try
        {
            made = await work;
        }
        catch (Exception why)
        {
            // A refusal is said by whoever says every other: under the field it is about, or as a toast of its own.
            if (Refusal.Find(why) is not null || Refusal.Of<NotAdmitted>(why) is not null || Authorization.HandlerForbiddenException.Find(why) is not null)
            {
                toast.Close();
            }
            else
            {
                toast.Ends(ToastLevel.Error, error(why));
                HandlerFault.IsSaid(why);
            }

            throw;
        }

        toast.Ends(ToastLevel.Success, success(made));
        return made;
    }

    /// <inheritdoc cref="Promise{T}(Task{T}, string, Func{T, string}, string)" />
    public static Task Promise(Task work, string loading, string success, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return Promise(work, loading, success, _ => error);
    }

    /// <inheritdoc cref="Promise{T}(Task{T}, string, Func{T, string}, string)" />
    public static Task Promise(Task work, string loading, string success, Func<Exception, string> error)
    {
        ArgumentNullException.ThrowIfNull(work);
        return Promise(Done(), loading, _ => success, error);

        async Task<bool> Done()
        {
            await work;
            return true;
        }
    }

    /// <summary>
    ///     Records this test's toasts instead of showing them: <c>using var toasts = Toast.Fake();</c>, then
    ///     <c>toasts.Shown("Saved").Once()</c>.
    /// </summary>
    public static ToastFake Fake() => new();

    /// <summary>What <see cref="Fake" /> put in the way of the session's toaster, for this test's flow alone.</summary>
    internal static readonly AsyncLocal<IToastQueue?> Faked = new();

    /// <summary>
    ///     An error toast from the framework itself, which may run where there is no session to show one in:
    ///     says whether it was queued.
    /// </summary>
    internal static bool TryError(string message) => TryShow(ToastLevel.Error, message);

    /// <summary>
    ///     A toast from the framework at <paramref name="level" />, in the session <paramref name="services" /> belong to — or
    ///     the ambient one — when it draws toasts: says whether it was queued.
    /// </summary>
    internal static bool TryShow(ToastLevel level, string message, IServiceProvider? services = null)
    {
        if (Faked.Value is { } fake)
        {
            fake.Queue(level, message);
            return true;
        }

        if (DrawnToaster(services) is not { } toaster)
        {
            return false;
        }

        toaster.Add(level, message);
        return true;
    }

    /// <summary>Whether <see cref="TryError" /> would be taken, for a caller whose sentence costs something to make.</summary>
    internal static bool IsDrawn => Faked.Value is not null || DrawnToaster(null) is not null;

    // A session that draws no toasts is passed over as well: one queued now would turn up, long after its
    // save, on whichever page first mounts an outlet.
    private static IToaster? DrawnToaster(IServiceProvider? services) =>
        (services ?? Ambient.Services)?.GetService<IToaster>() is { } toaster && toaster is not Toaster { HasOutlet: false }
            ? toaster
            : null;

    private static ShowingToast Show(ToastLevel level, string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var queue = Resolve();
        return new ShowingToast(queue, queue.Queue(level, message));
    }

    private static IToastQueue Resolve()
    {
        if (Faked.Value is { } fake)
        {
            return fake;
        }

        var toaster = Ambient.Require("Toast", "Inject IToaster there instead.").GetRequiredService<IToaster>();

        return toaster as IToastQueue ?? new AddOnly(toaster);
    }

    // A toaster of the app's own that is not Rask's: it takes the message, and the steps after it have nowhere to go.
    private sealed class AddOnly(IToaster toaster) : IToastQueue
    {
        public int Queue(ToastLevel level, string message)
        {
            toaster.Add(level, message);
            return -1;
        }

        public void Change(int id, Func<ToastMessage, ToastMessage> change)
        {
        }
    }
}
