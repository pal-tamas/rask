using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Cqrs.Client.Tests;

// Driven through the public surface — AddRaskCqrsClient, then IDispatcher — rather than by constructing
// the transport, so what is under test is what an app actually gets. The container's HttpClient is the
// seam: a browser client is expected to register one carrying its own origin, so a fake handler slots in
// exactly where a real browser's would.
public sealed class RemoteDispatchTests
{
    [Fact]
    public async Task A_query_travels_as_a_GET_with_the_message_in_the_url()
    {
        var handler = Handler(Json("""{"id":1,"name":"kettle"}"""));

        var result = await Dispatcher(handler).Query(new GetThing(1), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Get, handler.Request!.Method);
        Assert.Contains("/_rask/cqrs/request/", handler.Request.RequestUri!.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("Rask.Cqrs.Client.Tests.GetThing", handler.Request.RequestUri.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("m=", handler.Request.RequestUri.Query, StringComparison.Ordinal);
        Assert.Equal(new ThingDto(1, "kettle"), result);
    }

    [Fact]
    public async Task A_command_travels_as_a_POST_with_a_json_body()
    {
        var handler = Handler(new HttpResponseMessage(HttpStatusCode.NoContent));

        await Dispatcher(handler).Send(new RenameThing(1, "pan"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("application/json", handler.Request.Content!.Headers.ContentType!.MediaType);
        Assert.Contains("\"name\":\"pan\"", handler.Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_query_too_long_for_a_url_falls_back_to_POST_with_the_same_result()
    {
        // The fallback exists because a url ceiling differs per proxy: a query that only 414s in
        // production is the worst way to discover it. The result must be identical either way.
        var handler = Handler(Json("41"));

        var result = await Dispatcher(handler).Query(new CountThings(new string('x', 4000)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal(41, result);
    }

    [Fact]
    public async Task Both_verbs_carry_the_header_that_makes_cross_site_markup_unable_to_trigger_them()
    {
        var get = Handler(Json("""{"id":1,"name":"a"}"""));

        await Dispatcher(get).Query(new GetThing(1), TestContext.Current.CancellationToken);

        Assert.True(get.Request!.Headers.Contains(RemoteEndpointDefaults.RequestHeader));

        var post = Handler(new HttpResponseMessage(HttpStatusCode.NoContent));

        await Dispatcher(post).Send(new RenameThing(1, "b"), TestContext.Current.CancellationToken);

        Assert.True(post.Request!.Headers.Contains(RemoteEndpointDefaults.RequestHeader));
    }

    [Fact]
    public async Task The_per_request_hook_can_attach_credentials()
    {
        // The token case: no ambient cookie, so the app puts its bearer token on every request.
        var handler = Handler(Json("""{"id":1,"name":"a"}"""));
        var dispatcher = Dispatcher(handler, o => o.ConfigureRequest = (request, _) =>
        {
            request.Headers.Add("Authorization", "Bearer token-123");
            return Task.CompletedTask;
        });

        await dispatcher.Query(new GetThing(1), TestContext.Current.CancellationToken);

        Assert.Equal("Bearer token-123", handler.Request!.Headers.GetValues("Authorization").Single());
    }

    [Fact]
    public async Task A_message_carrying_a_file_is_sent_as_multipart()
    {
        var handler = Handler(Json("\"ok\""));
        var file = new PickedFile("a.png", "image/png", [1, 2, 3]);

        await Dispatcher(handler).Send(new AttachToThing(7, file), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.StartsWith("multipart/form-data", handler.Request.Content!.Headers.ContentType!.MediaType!, StringComparison.Ordinal);

        // The part is named by the index the JSON wrote, which is what pairs it back to its property.
        Assert.Contains("name=message", handler.Body!, StringComparison.Ordinal);
        Assert.Contains("name=0", handler.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failure_carries_the_status_and_the_problem_document()
    {
        var response = new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent(
                """{"type":"https://rask.dev/problems/unavailable","title":"Unavailable","detail":"down for upkeep"}""",
                Encoding.UTF8,
                "application/problem+json"),
        };

        var error = await Assert.ThrowsAsync<RemoteDispatchException>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Equal(500, error.StatusCode);
        Assert.Equal("https://rask.dev/problems/unavailable", error.ProblemType);
        Assert.Equal("down for upkeep", error.Detail);
        Assert.Equal("Rask.Cqrs.Client.Tests.GetThing", error.MessageName);
    }

    // A 403 with a sentence is the server's Forbidden again on this side: the base comes along with what it said.
    [Fact]
    public async Task A_forbidden_answer_that_says_why_is_Forbidden_with_its_sentence()
    {
        var response = new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent(
                """{"type":"https://rask.dev/problems/forbidden","title":"Forbidden","detail":"not a member"}""",
                Encoding.UTF8,
                "application/problem+json"),
        };

        var refused = await Assert.ThrowsAnyAsync<Forbidden>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Equal("not a member", refused.Sentence);
    }

    [Fact]
    public async Task A_problem_member_holding_an_object_is_stepped_over_and_the_rest_still_read()
    {
        var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(
                """{"type":{"href":"x"},"title":["Bad"],"detail":"name is taken","errors":{"Name":["taken"]}}""",
                Encoding.UTF8,
                "application/problem+json"),
        };

        var error = await Assert.ThrowsAnyAsync<RemoteDispatchException>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Equal(400, error.StatusCode);
        Assert.Null(error.ProblemType);
        Assert.Equal("name is taken", error.Detail);
        Assert.Equal(["taken"], error.Errors!["Name"]);
    }

    [Fact]
    public async Task A_rejection_names_its_fields_so_a_form_can_place_it()
    {
        var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(
                """{"title":"Validation failed","errors":{"Year":["That invoice number is taken."],"Number":["That invoice number is taken.","Number must be positive."],"":["The request is wrong."]}}""",
                Encoding.UTF8,
                "application/problem+json"),
        };

        var error = await Assert.ThrowsAnyAsync<RemoteDispatchException>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        // One failure per distinct message, over every field that carries it — the most the dictionary allows.
        var failures = Assert.IsAssignableFrom<Rask.Wire.IFieldFailures>(error).Failures;
        Assert.Equal(
            [("That invoice number is taken.", "Year,Number"), ("Number must be positive.", "Number"), ("The request is wrong.", "")],
            failures.Select(f => (f.Message, string.Join(',', f.Fields))));
        Assert.All(failures, f => Assert.Null(f.Marked));
        Assert.Equal(["That invoice number is taken."], error.Errors!["Year"]);
    }

    [Fact]
    public async Task A_404_that_says_what_is_not_there_is_Rasks_not_found_again_on_this_side()
    {
        var response = new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("""{"title":"Not found","status":404,"detail":"No such thing: 1."}""", Encoding.UTF8, "application/problem+json"),
        };

        var error = await Assert.ThrowsAnyAsync<NotFound>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Equal("No such thing: 1.", error.Message);
    }

    // A 409 with a sentence is the server's Conflict again on this side: the app's own case stays there, its base comes
    // along with what it said and the fields it named.
    [Fact]
    public async Task A_conflict_answer_that_says_why_is_Conflict_with_its_sentence_and_fields()
    {
        var response = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent(
                """{"title":"Conflict","status":409,"detail":"Már beadva.","errors":{"FiledOn":["Már beadva."]}}""",
                Encoding.UTF8,
                "application/problem+json"),
        };

        var refused = await Assert.ThrowsAnyAsync<Conflict>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(("Már beadva.", "Már beadva.", "FiledOn"), (refused.Sentence, failure.Message, Assert.Single(failure.Fields)));
    }

    [Fact]
    public async Task A_422_that_names_its_fields_is_UnprocessableContent_with_each_under_its_field()
    {
        var response = new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
        {
            Content = new StringContent(
                """{"title":"Unprocessable","status":422,"errors":{"Name":["Required."],"Code":["Too long."]}}""",
                Encoding.UTF8,
                "application/problem+json"),
        };

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Equal([("Required.", "Name"), ("Too long.", "Code")], refused.Failures.Select(static f => (f.Message, string.Join(',', f.Fields))));
        Assert.Equal("Required. Too long.", refused.Sentence);
    }

    [Fact]
    public async Task A_422_that_names_no_field_is_UnprocessableContent_saying_its_sentence_about_the_whole_request()
    {
        var response = new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
        {
            Content = new StringContent("""{"title":"Unprocessable","status":422,"detail":"The file is not a CSV."}""", Encoding.UTF8, "application/problem+json"),
        };

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(("The file is not a CSV.", 0), (failure.Message, failure.Fields.Count));
    }

    [Fact]
    public async Task A_malformed_problem_body_still_reports_the_status_it_came_with()
    {
        var response = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent("""{"title":"Conflict","detail":""", Encoding.UTF8, "application/problem+json"),
        };

        var error = await Assert.ThrowsAsync<RemoteDispatchException>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Equal(409, error.StatusCode);
        Assert.Null(error.Detail);
    }

    [Fact]
    public async Task A_problem_body_that_is_no_object_reads_as_an_empty_document()
    {
        var response = new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent("""["not","a","problem"]""", Encoding.UTF8, "application/json"),
        };

        var error = await Assert.ThrowsAsync<RemoteDispatchException>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Equal(403, error.StatusCode);
        Assert.Null(error.Detail);
        Assert.Null(error.Errors);
    }

    [Fact]
    public async Task An_errors_entry_that_is_no_list_of_sentences_is_stepped_over_and_the_sentences_kept()
    {
        var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(
                """{"title":"Bad","errors":{"Name":"taken","Code":["Too long.",7,{"x":1}]}}""",
                Encoding.UTF8,
                "application/problem+json"),
        };

        var error = await Assert.ThrowsAnyAsync<RemoteDispatchException>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Equal(["Code"], error.Errors!.Keys);
        Assert.Equal(["Too long."], error.Errors!["Code"]);
    }

    [Fact]
    public async Task A_failure_that_names_no_field_is_not_one_a_form_would_take_for_a_rejection()
    {
        var response = new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("""{"title":"Handler failed"}""", Encoding.UTF8, "application/problem+json"),
        };

        var error = await Assert.ThrowsAsync<RemoteDispatchException>(
            () => Dispatcher(Handler(response)).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.IsNotAssignableFrom<Rask.Wire.IFieldFailures>(error);
    }

    [Fact]
    public async Task A_request_that_never_reaches_the_server_reports_a_null_status()
    {
        // The null IS the signal — it is what separates "the server said no" from "there was no server".
        var error = await Assert.ThrowsAsync<RemoteDispatchException>(
            () => Dispatcher(Handler(new HttpRequestException("offline"))).Query(new GetThing(1), TestContext.Current.CancellationToken));

        Assert.Null(error.StatusCode);
        Assert.IsType<HttpRequestException>(error.InnerException);
    }

    /// <summary>
    ///     <c>options.Timeout</c> applies on the path a same-origin browser client actually takes.
    /// </summary>
    /// <remarks>
    ///     It did not (#893). <c>ResolveHttpClient</c> set <c>HttpClient.Timeout</c> only when it
    ///     constructed the client itself; a browser app hits the other branch and reuses the container's
    ///     <c>HttpClient</c>, whose <c>BaseAddress</c> is the page origin — so the option was accepted and
    ///     then disregarded on the default path, which is this repository's most expensive bug class.
    ///     <para>
    ///         The registration below deliberately leaves <c>HttpClient.Timeout</c> at its own default, as
    ///         a browser template's does — and the ELAPSED assertion is the load-bearing half. Without it
    ///         this test still passes against the bug, after ~100 s, on the client's own default timeout:
    ///         verified by reverting the fix, where it went green in 1 m 40 s instead of milliseconds.
    ///         Asserting only the exception would have been a test that passes for the wrong reason.
    ///     </para>
    /// </remarks>
    [Fact]
    public async Task The_configured_timeout_applies_to_a_client_the_app_registered()
    {
        using var handler = new HangingHandler();
        var started = System.Diagnostics.Stopwatch.StartNew();

        var error = await Assert.ThrowsAsync<RemoteDispatchException>(
            () => Dispatcher(handler, o => o.Timeout = TimeSpan.FromMilliseconds(80))
                .Query(new GetThing(1), TestContext.Current.CancellationToken));

        started.Stop();

        // Reported as "never reached the server", exactly as any other failure to arrive: the null status
        // is what separates it from an answer.
        Assert.Null(error.StatusCode);
        Assert.Equal("Rask.Cqrs.Client.Tests.GetThing", error.MessageName);

        // Generous against the 80 ms asked for, because this must not flake under a loaded gate — and
        // still an order of magnitude under the 100 s that HttpClient's own default would take, which is
        // the only thing this needs to separate.
        Assert.True(
            started.Elapsed < TimeSpan.FromSeconds(20),
            $"the configured 80 ms timeout was not what ended the request — it took {started.Elapsed}. "
            + "That is HttpClient's own default expiring instead, which is the bug (#893).");
    }

    [Fact]
    public async Task A_caller_cancelling_beats_the_timeout_and_still_propagates()
    {
        // The timeout must not swallow a cancellation the caller asked for — the linked source has to
        // keep the two distinguishable, or an unmounting component looks like a transport fault.
        using var handler = new HangingHandler();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Dispatcher(handler, o => o.Timeout = TimeSpan.FromMinutes(5))
                .Query(new GetThing(1), cts.Token));
    }

    [Fact]
    public async Task A_cancellation_the_caller_asked_for_propagates_rather_than_being_reported_as_a_transport_failure()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Dispatcher(Handler(Json("1"))).Query(new CountThings("x"), cts.Token));
    }

    [Fact]
    public async Task A_file_result_arrives_as_a_readable_download_with_its_name_and_type()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent("id,name\n1,kettle"u8.ToArray()),
        };
        response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
        response.Content.Headers.ContentDisposition =
            new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment") { FileName = "\"things.csv\"" };

        var download = await Dispatcher(Handler(response)).Query(new ExportThings(2026), TestContext.Current.CancellationToken);

        Assert.Equal("things.csv", download.FileName);
        Assert.Equal("text/csv", download.ContentType);

        using var reader = new StreamReader(download.OpenReadStream());
        Assert.Equal("id,name\n1,kettle", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Publishing_a_event_reaches_the_server()
    {
        var handler = Handler(new HttpResponseMessage(HttpStatusCode.Accepted));

        await Dispatcher(handler).Publish(new ThingRenamed(3), TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Contains("ThingRenamed", handler.Request.RequestUri!.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public void Registering_without_anywhere_to_send_says_what_to_do_about_it()
    {
        var services = new ServiceCollection();
        services.AddRaskCqrsClient();

        var error = Assert.Throws<InvalidOperationException>(() =>
            services.BuildServiceProvider().GetRequiredService<IRemoteDispatch>());

        Assert.Contains("BaseAddress", error.Message, StringComparison.Ordinal);
    }

    private static IDispatcher Dispatcher(HttpMessageHandler handler, Action<CqrsClientOptions>? configure = null)
    {
        var services = new ServiceCollection();

        // Timeout deliberately left at HttpClient's own default, the way a browser template's
        // registration does — so a test asserting options.Timeout cannot pass on the client's instead.
        services.AddSingleton(new HttpClient(handler) { BaseAddress = new Uri("https://unit.test/") });
        services.AddRaskCqrsClient(configure);
        return services.BuildServiceProvider().GetRequiredService<IDispatcher>();
    }

    private static FakeHandler Handler(HttpResponseMessage response) => new(response, null);

    private static FakeHandler Handler(Exception failure) => new(null, failure);

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    /// <summary>What a file input hands a component — the type a message declares, on every host.</summary>
    private sealed class PickedFile(string name, string contentType, byte[] bytes) : IRaskFile
    {
        public string Name => name;

        public long Size => bytes.Length;

        public string ContentType => contentType;

        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

        public Stream OpenReadStream(
            long maxAllowedSize = 512 * 1024,
            CancellationToken cancellationToken = default) =>
            bytes.Length > maxAllowedSize
                ? throw new IOException($"'{name}' is {bytes.Length} bytes, over the {maxAllowedSize} ceiling.")
                : new MemoryStream(bytes, writable: false);
    }

    /// <summary>A server that accepts the request and never answers — what a timeout is for.</summary>
    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            // Waits on the token rather than sleeping a fixed span, so the test finishes the moment
            // something cancels it and does not trade a real assertion for a timing race.
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }

    private sealed class FakeHandler(HttpResponseMessage? response, Exception? failure) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Request = request;

            // Read here rather than in the test: the content is disposed with the request, so a test
            // reading it afterwards would see an empty body and quietly assert nothing.
            if (request.Content is not null)
            {
                Body = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();

            return failure is not null ? throw failure : response!;
        }
    }
}
