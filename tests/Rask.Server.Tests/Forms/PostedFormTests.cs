using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Data;
using Rask.Server.Tests.Infrastructure;
using Rask.Tests.Shared;

namespace Rask.Server.Tests.Forms;

/// <summary>A form a browser sends by itself, as one without script does: read off the page it was served, and posted as HTML says.</summary>
public sealed class PostedFormTests : IDisposable
{
    private const string Typed = "Grüne Lampe & <b>";

    private readonly PostedStore _store = new();
    private readonly RaskTestHost _host;
    private string? _reader;

    public PostedFormTests() => _host = Host();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _host.Dispose();

    private RaskTestHost Host(Action<IServiceCollection>? services = null, Action<IApplicationBuilder>? middleware = null, Action<RaskServerOptions>? server = null) =>
        RaskTestHost.Create<PostedApp>(
            configureServices: all =>
            {
                all.AddSingleton(_store);
                services?.Invoke(all);
            },
            configureServer: server,
            configureMiddleware: app =>
            {
                app.Use((context, next) =>
                {
                    if (context.Request.Headers["reader"].ToString() is { Length: > 0 } id)
                    {
                        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "test"));
                    }

                    return next(context);
                });
                middleware?.Invoke(app);
            });

    // --- What is taken -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_field_that_was_changed_reaches_the_handler_and_the_answer_sends_the_reader_to_the_same_page()
    {
        var form = (await PageAsync("/orders/42?tab=b"))["order"];
        form.Set("Name", Typed).Set("Amount", "12").Set("Due", "2027-02-03").Set("Urgent", "on").Set("Colour", "blue").Set("Size", "l").Set("Note", "one\r\ntwo").Set("Secret", "correct-horse");

        using var answer = await PostAsync("/orders/42?tab=b", form);

        Assert.Equal((HttpStatusCode.SeeOther, "/orders/42?tab=b"), (answer.StatusCode, answer.Headers.Location?.OriginalString));
        Assert.Equal([$"{Typed}|12|2027-02-03|True|blue|l|one/two|correct-horse"], _store.Saved);
        Assert.Equal("no-store", answer.Headers.CacheControl?.ToString());
        Assert.Equal(1, _host.Store.Count); // the first page's; the one the post opened is gone with its answer
    }

    [Fact]
    public async Task What_was_left_alone_stays_as_it_was()
    {
        using var answer = await PostAsync("/", (await PageAsync("/"))["order"]);

        Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
        Assert.Equal(["Lamp|3|2027-01-05|False|red|m|first/second|"], _store.Saved);
    }

    [Fact]
    public async Task Of_two_forms_on_a_page_the_one_that_was_sent_is_taken()
    {
        using var answer = await PostAsync("/", (await PageAsync("/"))["search"].Set("q", "lamps"));

        Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
        Assert.Equal(["search:q"], _store.Saved); // and its handler never sees the sealed field
    }

    [Fact]
    public async Task Another_host_over_the_same_keys_takes_it()
    {
        var keys = Directory.CreateTempSubdirectory("rask-posts");
        try
        {
            using var drew = Host(all => Microsoft.AspNetCore.DataProtection.DataProtectionBuilderExtensions.PersistKeysToFileSystem(all.AddDataProtection(), keys));
            using var takes = Host(all => Microsoft.AspNetCore.DataProtection.DataProtectionBuilderExtensions.PersistKeysToFileSystem(all.AddDataProtection(), keys));

            using var answer = await PostAsync("/", (await PageAsync("/", drew))["order"].Set("Name", "Chair"), takes);

            Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
            Assert.StartsWith("Chair|", Assert.Single(_store.Saved), StringComparison.Ordinal);
        }
        finally
        {
            keys.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_handler_that_navigates_is_the_address_of_the_answer()
    {
        _store.Then = static _ =>
        {
            Go.To("/orders/43");
            return Task.CompletedTask;
        };

        using var answer = await PostAsync("/", (await PageAsync("/"))["order"]);

        Assert.Equal((HttpStatusCode.SeeOther, "/orders/43"), (answer.StatusCode, answer.Headers.Location?.OriginalString));
    }

    // --- What is refused by the form itself ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_refused_form_comes_back_with_its_messages_and_what_was_typed_and_is_taken_once_it_is_right()
    {
        var form = (await PageAsync("/"))["order"].Set("Name", "").Set("Amount", "12").Set("Secret", "correct-horse");

        using var refused = await PostAsync("/", form);
        var page = await ReadAsync(refused);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("A name is needed.", page.Html, StringComparison.Ordinal);
        Assert.Equal(("", "12"), (page["order"]["Name"], page["order"]["Amount"]));
        Assert.DoesNotContain("correct-horse", page.Html, StringComparison.Ordinal);
        Assert.Empty(_store.Saved);

        using var taken = await PostAsync("/", page["order"].Set("Name", "Chair"));

        Assert.Equal(HttpStatusCode.SeeOther, taken.StatusCode);
        Assert.StartsWith("Chair|12|", Assert.Single(_store.Saved), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_that_cannot_be_read_is_still_in_its_field_with_its_message()
    {
        using var refused = await PostAsync("/", (await PageAsync("/"))["order"].Set("Amount", "a \"dozen\""));
        var page = await ReadAsync(refused);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("a \"dozen\"", page["order"]["Amount"]);
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task A_handler_that_throws_has_used_its_stamp_and_the_page_that_answers_has_another()
    {
        _store.Then = static _ => throw new InvalidOperationException("the store is away");
        var form = (await PageAsync("/"))["order"].Set("Name", "Chair");

        using var failed = await PostAsync("/", form);
        var page = await ReadAsync(failed);
        _store.Then = null;
        using var again = await PostAsync("/", form);
        using var anew = await PostAsync("/", page["order"]);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, failed.StatusCode);
        Assert.Equal("Chair", page["order"]["Name"]);
        Assert.NotEqual(form.Stamp, page["order"].Stamp);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, HttpStatusCode.SeeOther), (again.StatusCode, anew.StatusCode));
        Assert.Equal(2, _store.Saved.Count); // the one that threw after it had saved, and the new one: never the old stamp again
    }

    // --- What nobody may send ------------------------------------------------------------------------------------------------------

    public static TheoryData<string?, string?, bool> Origins => new()
    {
        { "http://localhost", "same-origin", true },
        { "http://localhost", null, true },
        { "null", "same-origin", true }, // a page under no-referrer
        { "https://elsewhere.example", "cross-site", false },
        { "https://elsewhere.example", null, false },
        { "http://localhost", "cross-site", false },
        { "http://localhost", "same-site", false },
        { "null", null, false },
        { null, "none", false },
        { null, null, false }, // no browser
    };

    [Theory]
    [MemberData(nameof(Origins))]
    public async Task Only_a_page_of_this_app_may_send_one(string? origin, string? site, bool isTaken)
    {
        var form = (await PageAsync("/"))["order"];
        var drawn = _store.Drawn;

        using var answer = await PostAsync("/", form, origin: origin, site: site);

        Assert.Equal(isTaken ? HttpStatusCode.SeeOther : HttpStatusCode.Forbidden, answer.StatusCode);
        Assert.Equal(isTaken ? 1 : 0, _store.Saved.Count);
        Assert.Equal(isTaken, _store.Drawn > drawn); // refused, no page of the app is drawn
    }

    [Theory]
    [InlineData("ada", "grace")]
    [InlineData(null, "ada")] // drawn before signing in, sent after it
    [InlineData("ada", null)] // and the other way round
    public async Task One_readers_form_is_nothing_in_anothers_hands(string? drawnFor, string? sentBy)
    {
        _reader = drawnFor;
        var form = (await PageAsync("/"))["order"].Set("Name", "Chair");
        _reader = sentBy;

        await NothingRanAsync("/", form, "Lamp");
    }

    [Fact]
    public async Task What_was_typed_in_one_tenant_is_neither_run_nor_shown_in_another()
    {
        var tenant = Guid.NewGuid();
        using var host = Host(all => all.AddRaskTenant(_ => tenant));
        var form = (await PageAsync("/", host))["order"].Set("Name", "Chair");
        tenant = Guid.NewGuid();

        using var answer = await PostAsync("/", form, host);

        Assert.Equal((HttpStatusCode.Conflict, "Lamp"), (answer.StatusCode, (await ReadAsync(answer))["order"]["Name"]));
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task The_form_of_one_page_is_nothing_on_another() =>
        await NothingRanAsync("/orders/43", (await PageAsync("/orders/42"))["order"].Set("Name", "Chair"), "Lamp");

    [Fact]
    public async Task Without_its_stamp_or_with_another_it_is_not_taken()
    {
        var form = (await PageAsync("/"))["order"].Set("Name", "Chair");

        await NothingRanAsync("/", form with { Stamp = null }, "Lamp");
        await NothingRanAsync("/", form with { Stamp = form.Stamp![..^4] + "AAAA" }, "Lamp");
    }

    [Fact]
    public async Task A_field_the_page_does_not_draw_or_draws_disabled_is_not_written()
    {
        _store.LocksNote = true;
        using var answer = await PostAsync("/", (await PageAsync("/"))["order"].Set("Note", "forged").Set("IsPaid", "true").Set("Id", "1"));

        Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
        Assert.Contains("|first/second|", Assert.Single(_store.Saved), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_form_the_page_has_no_more_is_not_taken()
    {
        var form = (await PageAsync("/"))["order"];
        _store.HasForm = false;

        using var answer = await PostAsync("/", form);

        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        Assert.Empty(_store.Saved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_that_is_too_long_is_refused_before_the_page_is_opened(bool saysItsLength)
    {
        using var host = Host(server: static o => o.MaxInboundFrameBytes = 4096);
        var form = (await PageAsync("/", host))["order"].Set("Note", new string('x', 5000));
        var drawn = _store.Drawn;

        using var answer = await PostAsync("/", form, host, chunked: !saysItsLength);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, answer.StatusCode);
        Assert.Equal(drawn, _store.Drawn);
    }

    [Fact]
    public async Task One_with_more_fields_than_any_form_is_refused()
    {
        var form = (await PageAsync("/"))["order"];
        for (var i = 0; i < 1100; i++)
        {
            form.Set("x" + i, "1");
        }

        using var answer = await PostAsync("/", form);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, answer.StatusCode);
    }

    // A sign-in is slowed down by the address it comes from, as the session knows it.
    [Fact]
    public async Task The_handler_knows_the_address_it_was_sent_from()
    {
        var from = IPAddress.Parse("203.0.113.7");
        IPAddress? known = null;
        using var host = Host(middleware: app => app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = HttpMethods.IsPost(context.Request.Method) ? from : IPAddress.Loopback;
            return next(context);
        }));
        _store.Then = _ =>
        {
            known = Current.Service<Reader>().Address;
            return Task.CompletedTask;
        };

        using var answer = await PostAsync("/", (await PageAsync("/", host))["order"], host);

        Assert.Equal((HttpStatusCode.SeeOther, from), (answer.StatusCode, known));
    }

    [Fact]
    public async Task A_host_that_is_full_refuses_it_as_it_refuses_a_page()
    {
        var form = (await PageAsync("/"))["order"];
        _host.Store.MaxSessions = 1;

        using var refused = await PostAsync("/", form);
        _host.Store.MaxSessions = 2;
        using var taken = await PostAsync("/", form); // the refusal did not use its stamp up

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.SeeOther), (refused.StatusCode, taken.StatusCode));
        Assert.Single(_store.Saved);
    }

    // --- What changed meanwhile ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Over_a_row_somebody_changed_nothing_runs_and_the_reader_sees_it_with_what_they_typed()
    {
        var form = (await PageAsync("/"))["order"].Set("Name", Typed).Set("Urgent", "on").Set("Colour", "blue").Set("Size", "l").Set("Note", "mine").Set("Secret", "correct-horse");
        _store.Version = 2;
        _store.Heading = "An order, renamed"; // the words around the form moved with it

        using var answer = await PostAsync("/", form);
        var page = await ReadAsync(answer);

        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        Assert.Empty(_store.Saved);
        Assert.Contains("Someone changed this meanwhile.", page.Html, StringComparison.Ordinal);
        Assert.Contains("An order, renamed", page.Html, StringComparison.Ordinal);
        var back = page["order"];
        Assert.Equal((Typed, "on", "blue", "l", "mine", ""), (back["Name"], back["Urgent"], back["Colour"], back["Size"], back["Note"], back["Secret"]));
        Assert.DoesNotContain("correct-horse", page.Html, StringComparison.Ordinal);

        using var again = await PostAsync("/", back);
        Assert.Equal(HttpStatusCode.SeeOther, again.StatusCode);
    }

    [Fact]
    public async Task On_a_page_whose_rows_change_before_every_press_the_second_press_is_taken()
    {
        var form = (await PageAsync("/"))["order"].Set("Name", "Chair");
        _store.Beside++;
        using var first = await PostAsync("/", form);
        var page = await ReadAsync(first);
        _store.Beside++;

        using var second = await PostAsync("/", page["order"]);

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.SeeOther), (first.StatusCode, second.StatusCode));
        Assert.Single(_store.Saved);
    }

    // --- Once ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sent_twice_at_once_one_runs_and_both_are_told_where_it_went()
    {
        _store.Gate = new TaskCompletionSource();
        var form = (await PageAsync("/"))["order"];

        var first = PostAsync("/", form);
        await _store.Entered.Task.WaitAsync(Token);
        var second = PostAsync("/", form);
        _store.Gate.SetResult();
        using var one = await first;
        using var two = await second;

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.SeeOther), (one.StatusCode, two.StatusCode));
        Assert.Single(_store.Saved);
    }

    // The browser shows the answer to the second press and never the first one's: a double click must not lose the message and all that was typed.
    [Fact]
    public async Task A_refused_form_sent_twice_at_once_says_why_and_keeps_what_was_typed_in_both_answers()
    {
        var form = (await PageAsync("/"))["order"].Set("Name", "").Set("Note", Typed).Set("Secret", "correct-horse");

        var answers = await Task.WhenAll(PostAsync("/", form), PostAsync("/", form));

        foreach (var answer in answers)
        {
            using (answer)
            {
                var page = await ReadAsync(answer);
                Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.StatusCode);
                Assert.Contains("A name is needed.", page.Html, StringComparison.Ordinal);
                Assert.Equal(Typed, page["order"]["Note"]);
                Assert.DoesNotContain("correct-horse", page.Html, StringComparison.Ordinal);
                Assert.Contains("no-store", page.CacheControl, StringComparison.Ordinal);
            }
        }

        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task A_handler_that_threw_is_not_run_by_the_second_press_which_is_told_the_same()
    {
        _store.Then = static _ => throw new InvalidOperationException("the store is away");
        var form = (await PageAsync("/"))["order"].Set("Name", "Chair");

        using var one = await PostAsync("/", form);
        using var two = await PostAsync("/", form);
        var (first, second) = (await ReadAsync(one), await ReadAsync(two));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity), (one.StatusCode, two.StatusCode));
        Assert.Equal(first.Html, second.Html);
        Assert.Equal("Chair", second["order"]["Name"]);
        Assert.Single(_store.Saved); // it threw after it had saved
    }

    // What the first press saved is what has changed: nobody else did it.
    [Fact]
    public async Task The_second_press_of_a_form_that_was_saved_is_not_told_that_somebody_changed_it()
    {
        _store.Then = static store =>
        {
            store.Version++;
            store.Heading = "Saved";
            return Task.CompletedTask;
        };
        var form = (await PageAsync("/"))["order"].Set("Name", "Chair");

        using var one = await PostAsync("/", form);
        using var two = await PostAsync("/", form);

        Assert.Equal((HttpStatusCode.SeeOther, HttpStatusCode.SeeOther), (one.StatusCode, two.StatusCode));
        Assert.Single(_store.Saved);
    }

    [Theory]
    [InlineData(false)] // a rule said no: nothing was done that may not be done twice
    [InlineData(true)] // the handler had begun
    public async Task A_refused_page_reloaded_later_says_the_same_again_unless_the_handler_had_begun(bool begins)
    {
        var clock = new ManualClock(holdTimers: true);
        using var host = Host(all => all.AddSingleton<TimeProvider>(clock));
        _store.Then = static _ => throw new InvalidOperationException("the store is away");
        var form = (await PageAsync("/", host))["order"].Set("Name", begins ? "Chair" : "").Set("Note", Typed);

        using var refused = await PostAsync("/", form, host);
        clock.Advance(TimeSpan.FromMinutes(5));
        using var reloaded = await PostAsync("/", form, host);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(begins ? HttpStatusCode.SeeOther : HttpStatusCode.UnprocessableEntity, reloaded.StatusCode);
        Assert.Equal(begins ? 1 : 0, _store.Saved.Count);
    }

    // --- What is never shared and never said ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_page_has_stamps_of_its_own_and_is_kept_by_nobody()
    {
        var (one, two) = (await PageAsync("/"), await PageAsync("/"));

        Assert.NotEqual(one["order"].Stamp, two["order"].Stamp);
        Assert.NotEqual(one["order"].Stamp, one["search"].Stamp);
        Assert.Contains("no-store", one.CacheControl, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_typed_is_in_a_line_of_the_log()
    {
        var said = new System.Collections.Concurrent.ConcurrentQueue<RaskDiagnosticEvent>();
        using var capture = RaskDiagnostics.Capture(said.Enqueue);
        _store.Then = static _ => throw new InvalidOperationException("away");
        var form = (await PageAsync("/"))["order"].Set("Name", "never-written-down").Set("Secret", "correct-horse").Set("Amount", "not-a-number-either");

        using var refused = await PostAsync("/", form);
        await NothingRanAsync("/orders/43", form, "Lamp");
        using var threw = await PostAsync("/", (await PageAsync("/"))["order"].Set("Name", "never-written-down").Set("Secret", "correct-horse"));

        Assert.NotEmpty(said);
        foreach (var typed in (string[])["never-written-down", "correct-horse", "not-a-number-either"])
        {
            Assert.DoesNotContain(said, line => (line.Message + line.Exception).Contains(typed, StringComparison.Ordinal));
        }
    }

    // --- An app's own middleware in front ------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_form_the_apps_middleware_has_read_is_taken()
    {
        using var host = Host(middleware: static app => app.Use(async (context, next) =>
        {
            if (context.Request.HasFormContentType)
            {
                _ = await context.Request.ReadFormAsync(context.RequestAborted);
            }

            await next(context);
        }));

        using var answer = await PostAsync("/", (await PageAsync("/", host))["order"].Set("Urgent", "on"), host);

        Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
        Assert.Contains("|True|", Assert.Single(_store.Saved), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_body_the_apps_middleware_has_used_up_is_no_empty_form()
    {
        using var host = Host(middleware: static app => app.Use(async (context, next) =>
        {
            await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);
            await next(context);
        }));

        using var answer = await PostAsync("/", (await PageAsync("/", host))["order"], host);

        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        Assert.Empty(_store.Saved);
    }

    // --- The browser without script ------------------------------------------------------------------------------------------------

    private async Task NothingRanAsync(string path, ServedForm form, string drawnName)
    {
        using var answer = await PostAsync(path, form);
        var page = await ReadAsync(answer);

        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        Assert.Contains("The page wasn&#39;t ready to take what you sent, so nothing was changed.", page.Html, StringComparison.Ordinal);
        Assert.Equal(drawnName, page["order"]["Name"]); // what was typed is shown to nobody it may not belong to
        Assert.Empty(_store.Saved);
    }

    private Task<ServedPage> PageAsync(string path, RaskTestHost? host = null) => ServedPage.OpenAsync(host ?? _host, path, _reader);

    private static Task<ServedPage> ReadAsync(HttpResponseMessage answer) => ServedPage.ReadAsync(answer);

    private Task<HttpResponseMessage> PostAsync(string path, ServedForm form, RaskTestHost? host = null, string? origin = "http://localhost", string? site = "same-origin", bool chunked = false) =>
        ServedPage.SendAsync(host ?? _host, path, form, _reader, origin, site, chunked);
}
