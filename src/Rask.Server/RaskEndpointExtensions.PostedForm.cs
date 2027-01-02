using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Diagnostics;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;
using Rask.Data;
using Rask.Hosting.Shared;
using Rask.Server.Authentication;
using Rask.Server.Diagnostics;
using Rask.Server.Forms;
using Rask.Server.Http;
using Rask.Server.JSInterop;
using Rask.Server.Prerender;
using QueryString = Rask.Core.Routing.QueryString;

namespace Rask.Server;

// A form that arrives by the browser alone: the page's runtime never came, or none may run. The page is opened again by the code a GET runs, for who posts and by
// their right; the form is found in it, filled with what was posted and submitted through the dispatch of a live press, so every rule and every check of a live
// page holds here because it is the same one.
public static partial class RaskEndpointExtensions
{
    private static FormPosts CreateFormPosts(IServiceProvider services)
    {
        var clock = services.GetService<TimeProvider>() ?? TimeProvider.System;
        var lifetime = services.GetRequiredService<RaskServerLimits>().ResumeTokenLifetime is var resume && resume > TimeSpan.Zero ? resume : TimeSpan.FromHours(1);
        return new FormPosts(
            new FormStamps(services.GetRequiredService<IDataProtectionProvider>(), lifetime),
            new UsedStamps(clock, lifetime, SayStampsForgotten),
            new KeptPages(clock));
    }

    private static async Task TakePostAsync(HttpContext context, RaskRootSelector selector, string pathBase)
    {
        // What costs least and needs nothing of the app is asked first: nobody from outside makes this host read a body or draw a page.
        if (!context.Request.HasFormContentType)
        {
            await EarlyPost.Answer(context).ConfigureAwait(false);
            return;
        }

        if (!CameFromThisApp(context.Request))
        {
            await EarlyPost.Answer(context, StatusCodes.Status403Forbidden).ConfigureAwait(false);
            return;
        }

        var limits = context.RequestServices.GetRequiredService<RaskServerLimits>();
        var hadABody = context.Request.ContentLength is null or > 0;
        if (context.Request.ContentLength > limits.MaxInboundFrameBytes
            || await PostedFields.ReadAsync(context, limits.MaxInboundFrameBytes).ConfigureAwait(false) is not { } posted)
        {
            await EarlyPost.Answer(context, StatusCodes.Status413PayloadTooLarge).ConfigureAwait(false);
            return;
        }

        var posts = context.RequestServices.GetRequiredService<FormPosts>();
        posts.Stamps.TryOpen(posted.Stamp, UserOf(context), out var stamp, out var refusal);

        // The page as a GET opens it, waiting for all it loads: nobody hears what comes later.
        if (await OpenPageAsync(context, selector, pathBase, isFollowed: false).ConfigureAwait(false) is not var (session, render))
        {
            return;
        }

        if (render.Kind == PageRenderKind.Redirect || render.StatusCode >= StatusCodes.Status400BadRequest)
        {
            await AnswerAsync(context, context.RequestServices.GetRequiredService<LiveSessionStore>(), session, render, limits).ConfigureAwait(false);
            return;
        }

        var (form, why) = (default(PageForm), await MayBeTakenAsync(context, session, stamp).ConfigureAwait(false));
        if (why == NotTaken.None)
        {
            // Sent before, it goes where the first went, and is not judged: what has changed since is what that one saved.
            if (posts.Used.Find(stamp!.Once) is { } begun && await FollowAsync(context, session, begun).ConfigureAwait(false))
            {
                return;
            }

            (form, why) = Find(session, render, stamp);
        }

        if (why != NotTaken.None)
        {
            Say(why, refusal, posted.IsEmpty && hadABody);
            await AnswerNotTakenAsync(context, session, render, why, form, posted).ConfigureAwait(false);
            return;
        }

        await TakeOnceAsync(context, session, render, posts, new Arrived(form!, posted, stamp!)).ConfigureAwait(false);
    }

    // Stricter than SameOrigin.Allows, which lets a request through that names no origin: a browser always names one here.
    private static bool CameFromThisApp(HttpRequest request)
    {
        var site = request.Headers["Sec-Fetch-Site"].ToString();
        if (site.Length == 0)
        {
            return request.Headers.Origin.Count > 0 && SameOrigin.Allows(request);
        }

        // A page under a policy of no-referrer posts with an origin of "null", and the browser's own word beside it, which no page can write.
        return site is "same-origin" && (request.Headers.Origin.ToString() is "null" || SameOrigin.Allows(request));
    }

    private static string AddressOf(HttpRequest request) => request.PathBase + request.Path + request.QueryString;

    private static string? TenantOf(LiveSession session) => ResolvedTenant.For(session.Services)?.Tenant?.ToString("N");

    // Whether it is this page's, for this reader and in this tenant. Where it is not, nothing is said of it and nothing typed is shown.
    private static async Task<NotTaken> MayBeTakenAsync(HttpContext context, LiveSession session, FormStamp? stamp)
    {
        if (stamp is null)
        {
            return NotTaken.NoStamp;
        }

        if (!string.Equals(stamp.Address, AddressOf(context.Request), StringComparison.Ordinal))
        {
            return NotTaken.AnotherPage;
        }

        // Locked out since, rights taken away: the question before every event, asked before anything is said of the page.
        if (!await TryAskWhoAsync(session, "a posted form", CancellationToken.None).ConfigureAwait(false) || session.SignInEnded)
        {
            return NotTaken.NotAsked;
        }

        // Typed for one tenant, it is nothing in another: neither run nor shown.
        return string.Equals(stamp.Tenant, TenantOf(session), StringComparison.Ordinal) ? NotTaken.None : NotTaken.AnotherTenant;
    }

    // The form the stamp names, and whether it may run now. With a reason, the form is where what was typed is put back.
    private static (PageForm? Form, NotTaken Why) Find(LiveSession session, PageRenderResult render, FormStamp stamp)
    {
        var look = render.Forms?.FirstOrDefault(form => form.Look == stamp.Look);
        if (!ShowsTheSame(session, render, stamp))
        {
            return (look, NotTaken.ChangedMeanwhile);
        }

        if (look is null)
        {
            return (null, NotTaken.FormGone);
        }

        return (look, look.Place == stamp.Place ? NotTaken.None : NotTaken.ChangedMeanwhile);
    }

    private static bool ShowsTheSame(LiveSession session, PageRenderResult render, FormStamp stamp)
    {
        var rows = render.Rows ?? new ShownRows([]);
        return stamp.Rows is { } before
            ? !rows.AFormsOwnChanged(session.View, new ShownRows(new Dictionary<ulong, int>(before)))
            : stamp.Shown == rows.Digest;
    }

    // Last of all, so that no refusal uses the stamp up; and before the handler, so that one that throws has.
    private static async Task TakeOnceAsync(HttpContext context, LiveSession session, PageRenderResult render, FormPosts posts, Arrived arrived)
    {
        var (turn, isFirst) = posts.Used.Begin(arrived.Stamp.Once);
        while (!isFirst)
        {
            if (await FollowAsync(context, session, turn).ConfigureAwait(false))
            {
                return;
            }

            (turn, isFirst) = posts.Used.Begin(arrived.Stamp.Once);
        }

        string? sentTo = null;
        KeptPage? refused = null;
        try
        {
            sentTo = await RunAsync(context, session, arrived).ConfigureAwait(false);
            if (sentTo is null)
            {
                refused = await RefusedAsync(context, session, render, arrived).ConfigureAwait(false);
                posts.Kept.Keep(turn, refused, () =>
                {
                    if (!arrived.HasBegun)
                    {
                        posts.Used.GiveBack(arrived.Stamp.Once);
                    }
                });
            }
        }
        finally
        {
            turn.Done(sentTo); // before the answer is written: this one's reader may have gone already, pressing again
        }

        if (refused is not null)
        {
            await WriteKeptAsync(context, refused).ConfigureAwait(false);
            context.RequestServices.GetRequiredService<LiveSessionStore>().ScheduleRemoval(session.Id, GraceOf(context), SessionRemoval.Unconnected);
            return;
        }

        // A file the handler made waits under the session for the address the answer names.
        var store = context.RequestServices.GetRequiredService<LiveSessionStore>();
        if (sentTo!.Contains("/_rask/download/", StringComparison.Ordinal))
        {
            store.ScheduleRemoval(session.Id, GraceOf(context), SessionRemoval.Unconnected);
        }
        else
        {
            await store.RemoveAsync(session.Id, SessionRemoval.Redirected).ConfigureAwait(false);
        }

        SeeOther(context, sentTo);
    }

    // A form that was sent before, by a double click or a reload: waits for the first, and answers as that one was answered. False when it may be taken anew.
    private static async Task<bool> FollowAsync(HttpContext context, LiveSession session, UsedStamps.Turn turn)
    {
        var sentTo = await turn.Answer.WaitAsync(context.RequestAborted).ConfigureAwait(false);
        var page = turn.Page;
        if (sentTo is null && page is null && turn.IsGivenBack)
        {
            return false;
        }

        await context.RequestServices.GetRequiredService<LiveSessionStore>().RemoveAsync(session.Id, SessionRemoval.Redirected).ConfigureAwait(false);
        if (sentTo is null && page is not null)
        {
            await WriteKeptAsync(context, page).ConfigureAwait(false);
            return true;
        }

        SeeOther(context, sentTo ?? AddressOf(context.Request));
        return true;
    }

    private static TimeSpan GraceOf(HttpContext context) => context.RequestServices.GetRequiredService<RaskServerLimits>().UnconnectedSessionGracePeriod;

    private static Task WriteKeptAsync(HttpContext context, KeptPage page) =>
        WritePageAsync(context, page.SessionId, page.Status, page.Html, context.RequestServices.GetRequiredService<RaskServerLimits>());

    // The fields this page draws and that are enabled, then the submit: one batch through the dispatch of a live one. Answers where the reader goes; null when
    // the form was not taken.
    private static async Task<string?> RunAsync(HttpContext context, LiveSession session, Arrived arrived)
    {
        var (form, posted, stamp) = arrived;
        var events = new JsonArray([.. form.Controls.SelectMany(control => control.Events(posted))]);
        events.Add(new JsonObject { ["id"] = form.Submit, ["type"] = "submit", ["form"] = posted.Of(form.Controls) });
        foreach (var e in events)
        {
            // Read off the page as it was just drawn. A message that appears between two of them moves the ids behind it, and without this word a field's text
            // would be handed to the field next to it.
            e!["v"] = 0;
        }

        session.View.KeepPageForPress();

        var over = session.View.PostedFormOf(form.Submit);
        var (taken, begun, turnedAway) = (over?.Taken ?? 0, over?.Begun ?? 0, session.View.TurnedAway);
        arrived.FirstWord = (session.Services.GetService<IToaster>() as Toaster)?.Next ?? 0;

        var services = context.RequestServices;
        var taking = new SubmitTaken();
        var nobody = new NobodyConnected();
        var page = ShownVersions.Of(session.View);
        session.AttachTransport(nobody, CancellationToken.None);
        try
        {
            // Nobody is there to ask: a call into the browser ends as called off, rather than wait for good.
            session.Asked.End(session.Services.GetService<RaskJSRuntime>);
            (session.Taking, page.ShownBefore) = (taking, stamp.Rows is { } rows ? new ShownRows(new Dictionary<ulong, int>(rows)) : null);
            await DispatchBatchAsync(
                session, JsonSerializer.SerializeToElement(events), events.Count, services.GetService<RaskMetrics>(),
                services.GetRequiredService<RaskServerLimits>().HandlerTimeout, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            (session.Taking, page.ShownBefore) = (null, null);
            session.Asked.Again();
            session.DetachTransport(nobody);
            arrived.HasBegun = over is null || over.Begun > begun;
        }

        if (taking.SignIn is { } signIn)
        {
            return await SignedInAsync(context, session, signIn).ConfigureAwait(false) ? LiveOptions.PathBase + LocalUrl.Sanitize(signIn.ReturnUrl) : null;
        }

        if (taking.SentTo is not null || !(over is null ? taking.IsOver && session.View.TurnedAway == turnedAway : over.Taken > taken))
        {
            return taking.SentTo ?? MovedTo(context, session);
        }

        return MovedTo(context, session) ?? AddressOf(context.Request);
    }

    // What the live browser redeems with a request of its own is written into this answer.
    private static async Task<bool> SignedInAsync(HttpContext context, LiveSession session, AuthInstruction signIn) =>
        context.RequestServices.GetRequiredService<IAuthTicketStore>().TryRedeem(signIn.Ticket, session.Id, out var ticket)
        && await ApplyTicketAsync(context, ticket).ConfigureAwait(false) == StatusCodes.Status200OK;

    // The page's own guard, or a hook of it, may have moved it while the form ran: a role taken away by the handler itself.
    private static string? MovedTo(HttpContext context, LiveSession session)
    {
        var route = session.Services.GetRequiredService<RouteState>();
        var path = StripPathBase(context.Request.Path.Value ?? "/", LiveOptions.PathBase);
        return string.Equals(route.Path, path, StringComparison.Ordinal) ? null : LiveOptions.PathBase + LocalUrl.Sanitize(QueryString.Build(route.Path, route.Query));
    }

    // No browser waits for a frame of a session that runs a posted form: the answer to the post says where the handler went, and what follows in the batch were
    // events of a page that is left.
    private static bool IsLeftByThePost(LiveSession session, Navigator navigator, bool isLast, string? historyUrl, AuthInstruction? signIn)
    {
        if (session.Taking is not { } taking || taking.Ended(isLast, SentTo(session, navigator, historyUrl), signIn))
        {
            return false;
        }

        session.SuppressEventsUntilReconnect = true;
        return true;
    }

    // Where a handler that ran for a post sent its reader: a page outside the app, a file it made, or one of the app's addresses.
    private static string? SentTo(LiveSession session, Navigator navigator, string? historyUrl)
    {
        if (navigator.TryConsumeExit(out var exit))
        {
            return LocalUrl.Sanitize(exit);
        }

        if (session.Services.GetService<IDownloadSink>() is { } files && files.TryConsume(out var file) && file is not null)
        {
            return file.Url;
        }

        return historyUrl is null ? null : LiveOptions.PathBase + LocalUrl.Sanitize(historyUrl);
    }

    private static void SeeOther(HttpContext context, string address)
    {
        context.Response.StatusCode = StatusCodes.Status303SeeOther;
        context.Response.Headers.Location = address;
        context.Response.Headers.CacheControl = "no-store";
    }

    // Nothing ran: the page as it is now, what was typed, and the sentence.
    private static async Task AnswerNotTakenAsync(HttpContext context, LiveSession session, PageRenderResult render, NotTaken why, PageForm? form, PostedFields posted)
    {
        string said;
        using (RaskCultureScope.PushFrom(session.Services))
        {
            said = why is NotTaken.ChangedMeanwhile
                ? RaskStrings.Get(RaskString.ChangedMeanwhileReread, ChangedMeanwhile.RereadEnglish)
                : RaskStrings.Get(RaskString.SentTooEarly, EarlySubmit.English);
        }

        var typed = form is null ? [] : Retyped.Of(form, posted, static _ => true);
        await AnswerPostAsync(context, session, render, StatusCodes.Status409Conflict, new FormAnswer([new PageSentence(said, IsError: true)], form, typed, RowsFor(render))).ConfigureAwait(false);
    }

    // The handler or a rule said no: the page as the submit left it, with its messages.
    private static async Task<KeptPage> RefusedAsync(HttpContext context, LiveSession session, PageRenderResult before, Arrived arrived)
    {
        var limits = context.RequestServices.GetRequiredService<RaskServerLimits>();
        var drawn = await session.RenderInitialRootAsync(limits.InitialRenderQuiescenceTimeout, forPrint: false, forPost: true, CancellationToken.None).ConfigureAwait(false);

        // A form is known on the next post by how a fresh page draws it, without the messages and whatever else this one says.
        var fresh = before.Forms ?? [];
        PageForm[] forms = [.. drawn.Forms.Join(fresh, static form => (form.Submit, form.Look), static known => (known.Submit, known.Look), static (form, known) => form with { Place = known.Place })];
        var form = Array.Find(forms, one => string.Equals(one.Submit, arrived.Form.Submit, StringComparison.Ordinal));
        var was = arrived.Form.Controls;

        // What could not be read is in no model, and a live page leaves it in the field: here it is written back.
        var typed = form is null ? [] : Retyped.Of(form, arrived.Posted, control => control.IsInvalid && was.Any(one => string.Equals(one.Name, control.Name, StringComparison.Ordinal) && string.Equals(one.Value, control.Value, StringComparison.Ordinal)));
        var render = new PageRenderResult(PageRenderKind.Rendered, drawn.Html, null, session.LastRenderFault is null ? StatusCodes.Status422UnprocessableEntity : StatusCodes.Status500InternalServerError) { Forms = forms, Rows = drawn.Rows };
        var said = SaidTo(session, arrived.FirstWord, form?.Controls.Any(static control => control.IsInvalid) == true);
        return new KeptPage(render.StatusCode, StampPage(context, session, render with { Answer = new FormAnswer(said, form, typed, RowsFor(render)) }), session.Id);
    }

    // The messages that wait for a toast: an app's own toaster is opened by a script. The host's plain ones are in the page already. Where neither they nor a field
    // says anything, the page says itself that it did not work: a form that is not taken is never without a word.
    private static IReadOnlyList<PageSentence> SaidTo(LiveSession session, int first, bool aFieldSaysIt)
    {
        var toaster = session.Services.GetService<IToaster>() as Toaster;
        var said = toaster?.SaidSince(first) ?? [];
        if (said.Count == 0 && !aFieldSaysIt)
        {
            using var culture = RaskCultureScope.PushFrom(session.Services);
            return [new PageSentence(RaskStrings.Get(RaskString.HandlerFailed, HandlerFault.English), IsError: true)];
        }

        return toaster is { HasAppOutlet: true } ? [.. said.Select(static one => new PageSentence(one.Title is { } title ? title + ": " + one.Message : one.Message, one.Level == ToastLevel.Error))] : [];
    }

    private static IReadOnlyDictionary<ulong, int>? RowsFor(PageRenderResult render) =>
        render.Rows?.Versions is { Count: <= FormStamp.MostRows } rows ? rows : null;

    private static async Task AnswerPostAsync(HttpContext context, LiveSession session, PageRenderResult render, int status, FormAnswer answer)
    {
        var limits = context.RequestServices.GetRequiredService<RaskServerLimits>();
        await WritePageAsync(context, session, render with { StatusCode = status, Answer = answer }, limits).ConfigureAwait(false);
        context.RequestServices.GetRequiredService<LiveSessionStore>().ScheduleRemoval(session.Id, limits.UnconnectedSessionGracePeriod, SessionRemoval.Unconnected);
    }

    // The page with what it says to the post it answers.
    private static string WithAnswer(PageRenderResult render) => render.Answer is { } answer ? PageEdit.All(render.Html, [.. answer.Edits(render.Html)]) : render.Html;

    // The page with the script that keeps an early submit (EarlySubmit), and the sealed field in every form the browser can send alone: both in the one copy the script
    // costs. Written as the response leaves, behind everything a cache of ours holds: no two readers are ever handed one stamp.
    private static string WithFormFields(HttpContext context, LiveSession session, PageRenderResult render, string html, string said)
    {
        var head = EarlySubmit.Place(html);
        if (render.Forms is not { Count: > 0 } forms)
        {
            return head < 0 ? html : EarlySubmit.AddTo(html, said);
        }

        List<PageEdit> edits = [];
        if (head >= 0)
        {
            edits.Add(new PageEdit(head, 0, EarlySubmit.Tag(said)));
        }

        try
        {
            var stamps = context.RequestServices.GetRequiredService<FormPosts>().Stamps;
            var (address, tenant, shown, at) = (AddressOf(context.Request), TenantOf(session), render.Rows?.Digest ?? 0, 0);
            foreach (var form in forms)
            {
                // By its handler, which it alone names: the page has grown since the form was read. What is typed cannot write one: a quote is an entity there.
                at = html.IndexOf($" data-rask-on-submit=\"{form.Submit}\"", at, StringComparison.Ordinal);
                if (at < 0 || HtmlTag.End(html, at) is not (> 0 and var inside))
                {
                    break;
                }

                var rows = string.Equals(form.Submit, render.Answer?.Form?.Submit, StringComparison.Ordinal) ? render.Answer!.Rows : null;
                var stamp = stamps.Seal(new FormStamp(Guid.NewGuid(), address, form.Place, form.Look, tenant, shown, rows), UserOf(context));
                edits.Add(new PageEdit(inside, 0, $"<input type=\"hidden\" name=\"{FormData.StampField}\" value=\"{stamp}\" autocomplete=\"off\" data-rask-managed>"));
            }
        }
        catch (CryptographicException ex)
        {
            // The page is served all the same: its forms work once its runtime is there.
            RaskDiagnostics.ReportOnce("rask-form-stamp", RaskLogLevel.Warning, "Rask.Forms", () => $"Rask forms: no form can be sent before its page's runtime is there, for nothing can be sealed ({ex.Message})");
        }

        return PageEdit.All(html, edits);
    }

    private static void Say(NotTaken why, StampRefusal refusal, bool wasReadBefore)
    {
        if (wasReadBefore)
        {
            RaskDiagnostics.ReportOnce(
                "rask-form-body", RaskLogLevel.Warning, "Rask.Forms",
                static () => "Rask forms: a form arrived whose body somebody had read before: a middleware of the app's that reads Request.Body has to rewind it, or read Request.Form. Nothing was changed.");
        }

        RaskDiagnostics.Report(
            RaskLogLevel.Information, "Rask.Forms",
            $"Rask forms: a form that was sent without its page's runtime was not taken ({(why is NotTaken.NoStamp ? refusal.ToString() : why.ToString())}); nothing was changed.");
    }

    private static void SayStampsForgotten() =>
        RaskDiagnostics.ReportOnce(
            "rask-form-used", RaskLogLevel.Warning, "Rask.Forms",
            static () => "Rask forms: more forms arrived than are remembered as taken, so the oldest was forgotten: sent once more, it would run once more.");

    private sealed record Arrived(PageForm Form, PostedFields Posted, FormStamp Stamp)
    {
        /// <summary>The number of the first message said since it ran.</summary>
        internal int FirstWord { get; set; }

        /// <summary>A handler of the app's has begun for it.</summary>
        internal bool HasBegun { get; set; }
    }
}
