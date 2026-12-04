using System.Buffers;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using Rask.Hosting.Shared;
using Rask.Wire;

namespace Rask.Cqrs.Server;

/// <summary>Maps the two endpoints a Rask.Cqrs client dispatches to.</summary>
public static partial class RaskCqrsEndpointExtensions
{
    /// <summary>
    ///     Maps the <c>GET</c>/<c>POST</c> pair that receives remotely dispatched messages.
    /// </summary>
    /// <param name="endpoints">The app's endpoint route builder.</param>
    /// <returns>
    ///     The mapped endpoints, so an app can attach its own conventions —
    ///     <c>.RequireRateLimiting(…)</c>, CORS, output caching — in one line.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         Two routes, however many messages the app has. The verb carries the meaning
    ///         <see cref="IQuery{TResult}" /> and <see cref="ICommand" /> already declare in C#: a query is
    ///         safe and idempotent so it is a GET, anything that mutates is a POST. The message name is a
    ///         route segment, so logs, metrics and rate-limit partitions all get it without extra work.
    ///     </para>
    ///     <para>
    ///         Authorization is imperative rather than endpoint metadata, because two endpoints cannot
    ///         carry per-message policies. It fails closed: an unknown name never reaches a handler, and a
    ///         message whose author never considered authorization is rejected rather than exposed.
    ///     </para>
    /// </remarks>
    public static IEndpointConventionBuilder MapRaskCqrs(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var options = endpoints.ServiceProvider.GetService<CqrsServerOptions>()
                      ?? throw new InvalidOperationException(
                          "MapRaskCqrs() needs AddRaskCqrsServer() to have run during startup.");

        // Mapped bare, without a path base. A sub-path deploy is ASP.NET's job: UsePathBase strips the
        // prefix before routing, so baking it in here would map the endpoints one level too deep. The
        // client is the side that must ADD the prefix, because it is building an outgoing URL. Keeping
        // this package free of Rask.Core is what lets it serve a plain ASP.NET app too.
        var pattern = options.RoutePrefix + "/{name}";

        var uploads = endpoints.ServiceProvider.GetService<UploadSessionStore>()
                      ?? throw new InvalidOperationException(
                          "MapRaskCqrs() needs AddRaskCqrsServer() to have run during startup.");

        var faults = FaultAnswer.For(endpoints.ServiceProvider, options);

        var group = endpoints.MapGroup(string.Empty);
        group.MapGet(pattern, (RequestDelegate)(context => HandleAsync(context, options, faults, fromQuery: true)));
        group.MapPost(pattern, (RequestDelegate)(context => HandleAsync(context, options, faults, fromQuery: false)));

        // A third route, and only for bytes: a chunk of a file too large to ride in one request. It is a
        // literal segment under the same prefix, so it is covered by the same authorization and the same
        // CSRF header as the pair, and an app attaching a rate limit to the group gets it here too.
        group.MapPost(
            options.RoutePrefix + "/" + RemoteEndpointDefaults.UploadSegment,
            (RequestDelegate)(context => UploadChunkAsync(context, options, uploads)));

        // A fourth, for subscriptions: a long-lived GET answered with a server-sent event stream. Under the same
        // prefix for the same reasons as the upload route — one CSRF header, one authentication rule, one rate limit.
        group.MapGet(
            options.RoutePrefix + "/" + RemoteEndpointDefaults.EventsSegment + "/{name}",
            (RequestDelegate)(context => EventStream.ServeAsync(context, options)));

        return group;
    }

    /// <summary>Receives one chunk of a file and appends it to the session it names.</summary>
    /// <remarks>
    ///     Authenticated on exactly the same terms as a message, and never anonymously: an upload endpoint
    ///     open to the world is a free disk-filling service. Chunks carry no message name, so there is no
    ///     per-message [AllowAnonymous] to consult — a chunk always needs a caller.
    /// </remarks>
    private static async Task UploadChunkAsync(
        HttpContext context,
        CqrsServerOptions options,
        UploadSessionStore uploads)
    {
        if (await ReadChunkAsync(context, options).ConfigureAwait(false) is not { } chunk)
        {
            return;
        }

        // The chunk itself is capped before it is read. Chunking exists to bound memory and disk growth,
        // so an unbounded "chunk" would defeat the mechanism it is part of.
        var sizeLimit = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (sizeLimit is { IsReadOnly: false })
        {
            sizeLimit.MaxRequestBodySize = options.MaxUploadChunkBytes;
        }

        try
        {
            var name = Decode(context.Request.Headers[RemoteEndpointDefaults.UploadNameHeader].ToString());
            var contentType = Decode(context.Request.Headers[RemoteEndpointDefaults.UploadTypeHeader].ToString());

            var held = await uploads.AppendAsync(
                chunk.Caller, chunk.UploadId, chunk.FileIndex, chunk.Offset,
                string.IsNullOrEmpty(name) ? "file" : name, string.IsNullOrEmpty(contentType) ? null : contentType,
                context.Request.Body, options, context.RequestAborted)
                .ConfigureAwait(false);

            // The client's next chunk starts here. Echoed on success as well as on mismatch, so a resume
            // never has to guess.
            context.Response.Headers[RemoteEndpointDefaults.UploadOffsetHeader] =
                held.ToString(CultureInfo.InvariantCulture);
            context.Response.StatusCode = StatusCodes.Status204NoContent;
        }
        catch (UploadOffsetException ex)
        {
            // 409, not 400: the request is well-formed, it just does not follow on from what the server
            // holds. The offset it DOES hold rides along, which is what makes a resume possible.
            context.Response.Headers[RemoteEndpointDefaults.UploadOffsetHeader] =
                ex.Expected.ToString(CultureInfo.InvariantCulture);
            await ProblemAsync(context, StatusCodes.Status409Conflict, "Offset mismatch",
                $"The server holds {ex.Expected} bytes for this file.").ConfigureAwait(false);
        }
        catch (BadRequestException ex)
        {
            await ProblemAsync(context, ex.Status, ex.Title, ex.Detail).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client went away mid-chunk. The session keeps what arrived, so a retry resumes.
        }
    }

    private readonly record struct Chunk(string Caller, string UploadId, int FileIndex, long Offset);

    // The headers that say which chunk this is. Null once the refusal has been written.
    private static async Task<Chunk?> ReadChunkAsync(HttpContext context, CqrsServerOptions options)
    {
        if (!context.Request.Headers.ContainsKey(RemoteEndpointDefaults.RequestHeader))
        {
            await ProblemAsync(context, StatusCodes.Status400BadRequest, "Not a Rask.Cqrs request",
                $"The {RemoteEndpointDefaults.RequestHeader} header is required.").ConfigureAwait(false);
            return null;
        }

        var owner = Owner(context, options);
        if (owner is null)
        {
            await ProblemAsync(context, StatusCodes.Status401Unauthorized, "Unauthorized", null).ConfigureAwait(false);
            return null;
        }

        if (owner.Length == 0)
        {
            await ProblemAsync(context, StatusCodes.Status400BadRequest, "No stable user identity",
                "A chunked upload is scoped to the caller who opened it, so the signed-in principal needs a "
                + "name or a subject claim to scope it to.").ConfigureAwait(false);
            return null;
        }

        var uploadId = context.Request.Headers[RemoteEndpointDefaults.UploadHeader].ToString();
        if (string.IsNullOrEmpty(uploadId) || uploadId.Length > 64)
        {
            await ProblemAsync(context, StatusCodes.Status400BadRequest, "Malformed upload",
                $"The {RemoteEndpointDefaults.UploadHeader} header is required.").ConfigureAwait(false);
            return null;
        }

        if (!int.TryParse(
                context.Request.Headers[RemoteEndpointDefaults.UploadFileHeader].ToString(),
                NumberStyles.None, CultureInfo.InvariantCulture, out var fileIndex)
            || !long.TryParse(
                context.Request.Headers[RemoteEndpointDefaults.UploadOffsetHeader].ToString(),
                NumberStyles.None, CultureInfo.InvariantCulture, out var offset))
        {
            await ProblemAsync(context, StatusCodes.Status400BadRequest, "Malformed upload",
                "A chunk must name its file index and its offset.").ConfigureAwait(false);
            return null;
        }

        return new Chunk(owner, uploadId, fileIndex, offset);
    }

    /// <summary>
    ///     Who owns an upload session. Null when the caller is anonymous and the app requires a user.
    /// </summary>
    /// <remarks>
    ///     An upload id is not a capability: it is scoped to the caller who opened it, so guessing one
    ///     cannot inject bytes into another user's message or read back what they sent. Where the app has
    ///     turned authentication off entirely, every caller is the same anonymous owner — which is the
    ///     honest consequence of that setting rather than a hole this endpoint opens.
    /// </remarks>
    // A header carries a filename url-encoded: a raw one can hold CR/LF or non-ASCII, neither of which
    // belongs in a header value.
    private static string Decode(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            return string.Empty;
        }
    }

    private static string? Owner(HttpContext context, CqrsServerOptions options)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            // A STABLE per-user key, or nothing. Falling back to a shared bucket for a principal with no
            // identifier would let one signed-in user spend another's upload, which is the exact thing
            // scoping the session to its owner exists to prevent — so that case is refused, loudly.
            return context.User.Identity.Name
                   ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                   ?? context.User.FindFirst("sub")?.Value
                   ?? string.Empty;
        }

        // Anonymous callers are reachable only where the app has turned the authentication requirement
        // off, and then each is known by where it connects from: one shared owner would let a single
        // caller fill the open-upload quota and lock every other anonymous upload out.
        return options.RequireAuthenticatedUser
            ? null
            : "anonymous:" + ClientNetwork.Of(context.Connection.RemoteIpAddress);
    }

    private static async Task HandleAsync(HttpContext context, CqrsServerOptions options, FaultAnswer faults, bool fromQuery)
    {
        if (await AdmitAsync(context, options, fromQuery).ConfigureAwait(false) is not { LocalInvoker: { } invoker } contract)
        {
            return;
        }

        object message;
        try
        {
            message = fromQuery
                ? DecodeFromQuery(context, contract)
                : await DecodeFromBodyAsync(context, contract, options).ConfigureAwait(false);
        }
        catch (BadRequestException ex)
        {
            await ProblemAsync(context, ex.Status, ex.Title, ex.Detail).ConfigureAwait(false);
            return;
        }
        catch (JsonException ex)
        {
            await ProblemAsync(context, StatusCodes.Status400BadRequest, "Malformed message",
                faults.ShowsDetail ? ex.Message : null).ConfigureAwait(false);
            return;
        }
        catch (UnprocessableContent ex)
        {
            // A value object the client sent that its rules refuse: the codec checked every one as it read the
            // message, so the handler is never given it, and the caller is told each field at once.
            await ValidationFailedAsync(context, ex).ConfigureAwait(false);
            return;
        }

        var (completed, result) = await InvokeAsync(context, invoker, message, faults, RunsUntil(context, contract))
            .ConfigureAwait(false);
        if (completed)
        {
            await WriteResultAsync(context, contract, result).ConfigureAwait(false);
        }
    }

    // The message's contract once the request may reach it, or null once the refusal has been written.
    private static async Task<RemoteContract?> AdmitAsync(HttpContext context, CqrsServerOptions options, bool fromQuery)
    {
        // The header is the CSRF control: no form, <img> or <script> can set one, so neither endpoint is
        // reachable by cross-site markup — only by a same-origin fetch. Checked first because it is the
        // cheapest rejection available.
        if (!context.Request.Headers.ContainsKey(RemoteEndpointDefaults.RequestHeader))
        {
            await ProblemAsync(context, StatusCodes.Status400BadRequest, "Not a Rask.Cqrs request",
                $"The {RemoteEndpointDefaults.RequestHeader} header is required.").ConfigureAwait(false);
            return null;
        }

        var name = context.Request.RouteValues["name"] as string;
        RemoteContract? contract = null;
        if (!string.IsNullOrEmpty(name))
        {
            RemoteContractRegistry.TryGet(name, out contract);
        }

        // Authentication is checked BEFORE the name is judged, and deliberately. Answering 404 for an
        // unknown name but 401 for a known one would let an anonymous caller enumerate every message the
        // app has, one guess at a time. So an anonymous caller gets the same 401 either way, and only a
        // caller who has already proved who they are can tell a real name from a typo. A message whose
        // handler is [AllowAnonymous] is public by definition and is exempt.
        if (options.RequireAuthenticatedUser
            && contract?.AllowAnonymous != true
            && context.User.Identity?.IsAuthenticated != true)
        {
            await ProblemAsync(context, StatusCodes.Status401Unauthorized, "Unauthorized", null).ConfigureAwait(false);
            return null;
        }

        // Unknown, or known but unserviceable here: from outside those are the same thing, and the
        // difference is a map of the server's internals. Both land before anything from the body is
        // deserialized.
        if (contract?.LocalInvoker is null)
        {
            await ProblemAsync(context, StatusCodes.Status404NotFound, "Unknown message", null).ConfigureAwait(false);
            return null;
        }

        // Verb integrity: a command is never dispatchable over GET, so a mutating message cannot be
        // triggered by a URL, a prefetch, or a link scanner.
        if (fromQuery && contract.Kind != RemoteMessageKind.Query)
        {
            await ProblemAsync(context, StatusCodes.Status405MethodNotAllowed, "Method not allowed",
                $"'{name}' mutates state, so it must be sent as a POST.").ConfigureAwait(false);
            return null;
        }

        return await AuthorizedAsync(context, contract).ConfigureAwait(false) ? contract : null;
    }

    // What stops the handler. A query is the caller's to abandon; a command once sent runs to its end — a tab that
    // closes mid-save aborts the fetch, not the write — and only the host stopping ends it (CommandLifetime).
    private static CancellationToken RunsUntil(HttpContext context, RemoteContract contract) =>
        contract.Kind is RemoteMessageKind.VoidCommand or RemoteMessageKind.ResultCommand
            ? CommandLifetime.Of(context.RequestServices)
            : context.RequestAborted;

    // Runs the handler. Not completed when a failure has already been answered.
    private static async Task<(bool Completed, object? Result)> InvokeAsync(
        HttpContext context,
        RemoteLocalInvoker invoker,
        object message,
        FaultAnswer faults,
        CancellationToken runsUntil)
    {
        try
        {
            var result = await invoker(context.RequestServices, message, runsUntil)
                .ConfigureAwait(false);
            return (true, result);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client went away. Nothing to write to, and nothing went wrong.
            return (false, null);
        }
        catch (UnprocessableContent ex)
        {
            // Before the blanket catch below, or a rejected request would read as a server fault: a 500
            // saying "Handler failed" for a request the handler was deliberately never given.
            await ValidationFailedAsync(context, ex).ConfigureAwait(false);
            return (false, null);
        }
        catch (Conflict ex)
        {
            // A business refusal — a step's precondition, a record in use, a save over a newer one: a 409 that says why.
            await ProblemAsync(
                context, StatusCodes.Status409Conflict, "Conflict", ex.Sentence, ValidationProblemType,
                FieldFailureMap.ToDictionary(ex.Failures)).ConfigureAwait(false);
            return (false, null);
        }
        catch (NotAdmitted ex)
        {
            // A handler that dispatched on to a request this caller may not send: theirs to be refused, not a fault.
            await RefusedAsync(context, ex).ConfigureAwait(false);
            return (false, null);
        }
        catch (Forbidden ex)
        {
            // The app's own "you may not": its sentence is written for the caller.
            await ProblemAsync(context, StatusCodes.Status403Forbidden, "Forbidden", ex.Sentence).ConfigureAwait(false);
            return (false, null);
        }
        catch (NotFound ex)
        {
            // What the handler looked for is not there (`Find(id)`, `First()`): a 404 that says it, as a page's would be.
            await ProblemAsync(context, StatusCodes.Status404NotFound, "Not found", ex.Sentence).ConfigureAwait(false);
            return (false, null);
        }
        catch (Exception ex) when (ex is IFieldFailures { Failures.Count: > 0 } refusal)
        {
            // Another exception saying no in sentences written for the caller, naming its fields: a 400 that says them, with the `errors` a client's form places under its fields.
            await ProblemAsync(
                context,
                StatusCodes.Status400BadRequest,
                "Refused",
                string.Join(' ', refusal.Failures.Select(static failure => failure.Message).Distinct(StringComparer.Ordinal)),
                ValidationProblemType,
                FieldFailureMap.ToDictionary(refusal.Failures)).ConfigureAwait(false);
            return (false, null);
        }
        catch (Exception ex)
        {
            // Opaque outside Development: an exception message is written for an operator, not for a
            // browser, and routinely names tables, paths and internal identifiers. The reference is what
            // the caller can quote, and the log line beside the exception carries the same one.
            await ProblemAsync(context, StatusCodes.Status500InternalServerError, "Handler failed",
                faults.ShowsDetail ? ex.ToString() : null, ProblemType, errors: null, faults.Record(ex)).ConfigureAwait(false);
            return (false, null);
        }
    }

    // The 422 a request that failed validation is answered with: its errors, under the fields a client's form shows them.
    internal static Task ValidationFailedAsync(HttpContext context, UnprocessableContent refusal) =>
        ProblemAsync(
            context,
            StatusCodes.Status422UnprocessableEntity,
            "Validation failed",
            detail: null,
            ValidationProblemType,
            refusal.Errors);

    private static Task<bool> AuthorizedAsync(HttpContext context, RemoteContract contract) =>
        AuthorizedAsync(
            context, contract.Name, contract.AllowAnonymous, contract.RequiresAuthentication, contract.RoleSets, contract.Policies);

    // The one authorization check, for a request (the handler's attributes) and a subscription (the event's).
    internal static async Task<bool> AuthorizedAsync(
        HttpContext context,
        string name,
        bool allowAnonymous,
        bool requiresAuthentication,
        IReadOnlyList<string> roleSets,
        IReadOnlyList<string> policies)
    {
        if (allowAnonymous)
        {
            return true;
        }

        // The decision local dispatch makes too. RequireAuthenticatedUser may be off, so a bare [Authorize] is its own ask.
        var refusal = await RequestAccess
            .Refusal(context.User, name, requiresAuthentication, roleSets, policies, context.RequestServices)
            .ConfigureAwait(false);

        if (refusal is not null)
        {
            await RefusedAsync(context, refusal).ConfigureAwait(false);
            return false;
        }

        return true;
    }

    // Opaque, like every other refusal here: the message names what the handler requires, which is the server's business.
    private static Task RefusedAsync(HttpContext context, NotAdmitted refusal) =>
        refusal.IsAuthenticated
            ? ProblemAsync(context, StatusCodes.Status403Forbidden, "Forbidden", null)
            : ProblemAsync(context, StatusCodes.Status401Unauthorized, "Unauthorized", null);

    private static object DecodeFromQuery(HttpContext context, RemoteContract contract)
    {
        var encoded = context.Request.Query[RemoteEndpointDefaults.MessageQueryParameter].ToString();
        if (string.IsNullOrEmpty(encoded))
        {
            throw new BadRequestException(
                StatusCodes.Status400BadRequest,
                "Missing message",
                $"A query carries its message in the '{RemoteEndpointDefaults.MessageQueryParameter}' parameter.");
        }

        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(encoded));
        reader.Read();
        return contract.ReadMessage(ref reader, []);
    }

    private static async Task<object> DecodeFromBodyAsync(
        HttpContext context,
        RemoteContract contract,
        CqrsServerOptions options)
    {
        if (context.Request.HasFormContentType && contract.CarriesFiles)
        {
            return await DecodeMultipartAsync(context, contract, options).ConfigureAwait(false);
        }

        var payload = await ReadCappedAsync(context.Request.Body, options.MaxRequestBytes, context.RequestAborted)
            .ConfigureAwait(false);

        // A message whose files arrived ahead of it spends its session here. The JSON is identical either
        // way - a file is an index - so the only thing that changes is where the indices resolve from.
        var uploadId = context.Request.Headers[RemoteEndpointDefaults.UploadHeader].ToString();
        if (!string.IsNullOrEmpty(uploadId))
        {
            var owner = Owner(context, options);
            if (string.IsNullOrEmpty(owner))
            {
                throw new BadRequestException(StatusCodes.Status401Unauthorized, "Unauthorized", null);
            }

            var uploads = context.RequestServices.GetRequiredService<UploadSessionStore>();
            IDisposable? leftovers = null;
            var assembled = uploads.Take(owner, uploadId, parts =>
                            {
                                leftovers = parts;
                                context.Response.RegisterForDispose(parts);
                            })
                            ?? throw new BadRequestException(
                                StatusCodes.Status400BadRequest, "Unknown upload",
                                "That upload session has expired, was already spent, or belongs to "
                                + "somebody else.");

            try
            {
                var sessionReader = new Utf8JsonReader(payload);
                sessionReader.Read();
                return contract.ReadMessage(ref sessionReader, assembled);
            }
            catch
            {
                // A message that does not decode reaches no handler, so its parts are deleted now rather
                // than after the response: the refusal is sent with nothing of the upload left on disk.
                leftovers?.Dispose();
                throw;
            }
        }

        var reader = new Utf8JsonReader(payload);
        reader.Read();
        return contract.ReadMessage(ref reader, []);
    }

    private static async Task<object> DecodeMultipartAsync(
        HttpContext context,
        RemoteContract contract,
        CqrsServerOptions options)
    {
        // The cap has to be applied BEFORE the body is read, not checked after. ReadFormAsync consumes
        // and spools the entire upload, so a limit enforced on the other side of it has already let a
        // sender write as much as they liked to the server's disk — the check would report the attack
        // rather than prevent it. Set here, Kestrel enforces it while reading and aborts mid-stream.
        var sizeLimit = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (sizeLimit is { IsReadOnly: false })
        {
            sizeLimit.MaxRequestBodySize = options.MaxUploadBytes;
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);

        if (form.Files.Count > options.MaxFileCount)
        {
            throw new BadRequestException(
                StatusCodes.Status413PayloadTooLarge,
                "Too many files",
                $"At most {options.MaxFileCount} files may travel with one message.");
        }

        var files = Files(form.Files, options);

        var json = form["message"].ToString();
        if (string.IsNullOrEmpty(json))
        {
            throw new BadRequestException(
                StatusCodes.Status400BadRequest, "Missing message", "The multipart body has no 'message' part.");
        }

        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
        reader.Read();
        return contract.ReadMessage(ref reader, files);
    }

    private static List<RemoteFile> Files(IFormFileCollection formFiles, CqrsServerOptions options)
    {
        long total = 0;

        // Each part goes to the slot its own name declares, rather than to its position in a sort. The
        // part name is the index the client's JSON wrote where the file's contents would go, and that
        // pairing is the only thing putting a file back on the property it came from. Sorting the names
        // as text mispairs them from ten files up — "10" sorts before "2" — which does not fail, it
        // quietly hands a handler somebody else's file.
        var slots = new RemoteFile?[formFiles.Count];

        foreach (var file in formFiles)
        {
            if (!int.TryParse(file.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                || index >= slots.Length)
            {
                throw new BadRequestException(
                    StatusCodes.Status400BadRequest,
                    "Malformed upload",
                    "Every file part must be named with the index its message reserved for it.");
            }

            if (slots[index] is not null)
            {
                throw new BadRequestException(
                    StatusCodes.Status400BadRequest,
                    "Malformed upload",
                    $"Two file parts claim index {index}.");
            }

            total += file.Length;
            if (total > options.MaxUploadBytes)
            {
                throw new BadRequestException(
                    StatusCodes.Status413PayloadTooLarge,
                    "Upload too large",
                    $"The upload exceeds the {options.MaxUploadBytes} byte limit.");
            }

            var captured = file;
            slots[index] = RemoteFile.FromStream(
                captured.FileName,
                captured.ContentType,
                captured.Length,
                _ => captured.OpenReadStream());
        }

        // Every reserved index must have arrived. A gap is a truncated or tampered body, and letting it
        // through would hand the handler a null where the message's own shape says a file must be.
        var files = new List<RemoteFile>(slots.Length);
        foreach (var slot in slots)
        {
            files.Add(slot ?? throw new BadRequestException(
                StatusCodes.Status400BadRequest,
                "Malformed upload",
                "The multipart body is missing a file part its message declared."));
        }

        return files;
    }

    // Reads at most `limit` bytes and rejects anything longer, so an oversized request costs a buffer of
    // the limit rather than a buffer of whatever the sender chose.
    private static async Task<byte[]> ReadCappedAsync(Stream body, long limit, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            int read;
            while ((read = await body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > limit)
                {
                    throw new BadRequestException(
                        StatusCodes.Status413PayloadTooLarge,
                        "Request too large",
                        $"The message exceeds the {limit} byte limit.");
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }

        return buffer.ToArray();
    }

    private static async Task WriteResultAsync(HttpContext context, RemoteContract contract, object? result)
    {
        if (contract.ReturnsFile)
        {
            if (result is not FileDownload download)
            {
                await ProblemAsync(context, StatusCodes.Status500InternalServerError, "Handler failed", null)
                    .ConfigureAwait(false);
                return;
            }

            context.Response.ContentType = download.ContentType;
            context.Response.ContentLength = download.Length;

            // Paired deliberately: an attachment disposition tells the browser to save rather than render,
            // and nosniff stops it second-guessing the content type on a file a user supplied.
            context.Response.Headers[HeaderNames.ContentDisposition] =
                new ContentDispositionHeaderValue("attachment") { FileNameStar = SafeLeaf(download.FileName) }.ToString();
            context.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";

            await download.WriteTo(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
            return;
        }

        if (contract.WriteResult is null)
        {
            context.Response.StatusCode = contract.Kind == RemoteMessageKind.Event
                ? StatusCodes.Status202Accepted
                : StatusCodes.Status204NoContent;
            return;
        }

        context.Response.ContentType = "application/json";

        // Per-user by nature, so never storable by a shared cache. A query opts into caching explicitly: that
        // is not something an endpoint should decide on a handler's behalf.
        context.Response.Headers[HeaderNames.CacheControl] = "no-store";

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            contract.WriteResult(writer, result);
        }

        await context.Response.Body.WriteAsync(buffer.WrittenMemory, context.RequestAborted).ConfigureAwait(false);
    }

    // A client-supplied filename reaches a header here, so it is reduced to a leaf: a path separator or a
    // traversal segment in a Content-Disposition is a real attack, not a hypothetical one.
    private static string SafeLeaf(string fileName)
    {
        var leaf = fileName;
        var slash = leaf.LastIndexOfAny(['/', '\\']);
        if (slash >= 0)
        {
            leaf = leaf[(slash + 1)..];
        }

        leaf = leaf.Replace("\"", string.Empty, StringComparison.Ordinal).Trim();
        return string.IsNullOrEmpty(leaf) || leaf is "." or ".." ? "download" : leaf;
    }

    internal static Task ProblemAsync(HttpContext context, int status, string title, string? detail) =>
        ProblemAsync(context, status, title, detail, ProblemType, errors: null);

    // Validation is the one failure whose text is written FOR the caller.
    //
    // Everything else here is opaque on purpose — an exception message names tables, paths and
    // credentials, and is meant for an operator reading a log. A validation message is the opposite: it
    // was authored to be shown to whoever sent the request, and withholding it would leave a client
    // able to say only "something was wrong". So it gets its own problem type and carries an `errors`
    // object, the same shape ASP.NET's ValidationProblemDetails uses and every HTTP client already
    // understands.
    private static async Task ProblemAsync(
        HttpContext context,
        int status,
        string title,
        string? detail,
        string type,
        IReadOnlyDictionary<string, string[]>? errors,
        string? reference = null)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", type);
            writer.WriteString("title", title);
            writer.WriteNumber("status", status);
            if (detail is not null)
            {
                writer.WriteString("detail", detail);
            }

            if (reference is not null)
            {
                writer.WriteString("reference", reference);
            }

            if (errors is not null)
            {
                writer.WriteStartObject("errors");
                foreach (var (field, messages) in errors)
                {
                    writer.WriteStartArray(field);
                    foreach (var message in messages)
                    {
                        writer.WriteStringValue(message);
                    }

                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        await context.Response.Body.WriteAsync(buffer.WrittenMemory, context.RequestAborted).ConfigureAwait(false);
    }

    private const string ProblemType =
        "https://github.com/pal-tamas/rask/blob/main/docs/cqrs.md#remote-errors";

    /// <summary>
    ///     The <c>type</c> a validation failure carries. Stable across releases, so it is the right
    ///     thing for a client to branch on.
    /// </summary>
    internal const string ValidationProblemType =
        "https://github.com/pal-tamas/rask/blob/main/docs/validation.md#rejected";

}
