# Rask.Api.Client

Call your own API classes (and opted-in API controllers) from C# with **no URL at the call site**.

```csharp
// Server/Post.cs — an Api class
[Route("/api/posts/{Id}")]
public sealed class Post(AppDb db) : Api
{
    public int Id { get; set; }

    public Task<PostView> Query() => db.Posts.View(Id);
}

// Any component. ApiClient is generated from the declaration above: one method per class, named after it.
public sealed class PostDetail(ApiClient api) : Component
{
    protected override async Task OnMount() => _post = await api.Post(Id);
}
```

```csharp
services.AddRaskApiClient();   // registers every generated client
```

The endpoint you already wrote is the source of truth. A source generator reads its routes, verbs,
parameters and response types, and emits one method per Api class (and one client class per opted-in controller) — so the URL, the verb, the
request shape and the response shape are never restated. Rename a route on the server and the call site
stops compiling, instead of 404ing in production.

A `Query` whose inputs do not fit an address is sent as HTTP `QUERY` with a JSON body. The inside page proof
(`rask-page`) is sent by the WebAssembly host's `HttpClient` by itself.

Reflection-free JSON throughout, so it publishes clean under the WASM/AOT trimmer. In a one-project
app with a `Client/` browser half the client crosses into the browser bundle automatically, even though the class under
`Server/` is never compiled there.

## Failures

`ApiException.StatusCode` is `null` when the request never reached a server — DNS, TLS, a dropped
connection, a timeout — with the cause in `InnerException`. A status means the server answered and said
no. Blurring the two makes "is it down, or am I wrong?" unanswerable:

```csharp
catch (ApiException ex) when (ex.StatusCode is null) { /* offline: queue it */ }
catch (NotFound)                                      { /* gone: show empty  */ }
catch (Conflict refused)                              { /* said no: show refused.Sentence */ }
```

A refusal arrives as the same kind the server threw: `Conflict` (409), `NotFound` (404), `Forbidden` (403),
`UnprocessableContent` (422, with the failing fields).

Pairs with `Rask.Api`, which hosts the endpoints. Documentation: <https://rask.sh>
