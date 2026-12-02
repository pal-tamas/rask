using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Security.Claims;
using Rask.Core.Authentication;
using Rask.Core.Live;
using Rask.Cqrs;

namespace Rask.Querying;

/// <summary>The session's cache. One instance per live session, by DI scope.</summary>
#pragma warning disable CA1001 // Stopped by SessionQueryClientOwner: an event's scope hands this client out, and would dispose it.
internal sealed class SessionQueryClient : IQueryClient
#pragma warning restore CA1001
{
    private readonly Dictionary<QueryKey, QueryEntry> _entries = [];
    private readonly IDispatcher _dispatcher;
    private readonly Lock _gate = new();
    private readonly TimeProvider _time;

    // Which entity name, as a DataChanged carries it, invalidates which key prefixes. A prefix rather than the
    // entity itself because the two kinds of live query are keyed differently: a query keyed by the thing it reads
    // (QueryKey.For<Order>) is reached by typeof(Order), while a message query is keyed by ITSELF, so a write to
    // Order has to invalidate typeof(GetOrders). One listener for the whole session serves both.
    private readonly Dictionary<string, HashSet<Type>> _live = new(StringComparer.Ordinal);
    private CancellationTokenSource? _listening;

    // What this session watches process-wide, let go with the session.
    private readonly List<IDisposable> _watches = [];
    private DateTimeOffset _listeningSince;

    // The session's own lifetime, cancelled by Stop: a fetch or a poll still running when the session ends is work
    // for nobody. Its token is kept apart, so a fetch linking to it as the session stops finds it cancelled rather
    // than a disposed source.
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _lifetimeToken;

    // Whose reads these are. When the session's user becomes another, or the same one with other rights, what
    // was read for the one before is not theirs to see (Forget).
    private readonly IUserProvider? _users;
    private ClaimsPrincipal? _readFor;

    public SessionQueryClient(
        IDispatcher dispatcher, TimeProvider? time = null, IUserProvider? users = null, PageVisibility? visibility = null)
    {
        _dispatcher = dispatcher;
        _lifetimeToken = _lifetime.Token;
        Visibility = visibility;
        _time = time ?? Clock.TimeProvider;
        _users = users;
        if (users is not null)
        {
            _readFor = users.Current;
            users.Changed += OnUserChanged;
        }
    }

    // A principal replaced by one that says the same — a reconnect, a token issued again — changes nothing here.
    private void OnUserChanged(object? sender, EventArgs e)
    {
        var now = _users!.Current;
        var before = Interlocked.Exchange(ref _readFor, now);
        if (before is null || !PrincipalRights.Same(before, now))
        {
            Forget();
        }
    }

    /// <summary>Whether the reader's tab is in sight, where the host says so: a polling query waits while it is not.</summary>
    internal PageVisibility? Visibility { get; }

    /// <summary>The session's clock: what a poll waits on, so a test can move it rather than wait for it.</summary>
    internal TimeProvider Time => _time;

    /// <summary>Cancelled when the session ends (<see cref="Stop" />).</summary>
    internal CancellationToken Lifetime => _lifetimeToken;

    /// <summary>Stops the live-refresh listener when the session's scope ends (<see cref="SessionQueryClientOwner" />).</summary>
    /// <remarks>
    ///     Not <see cref="IDisposable" />: an event's scope hands out the session's client (it is the session's, see
    ///     <c>SessionScoped</c>), and a scope disposes what it hands out.
    /// </remarks>
    internal void Stop()
    {
        if (_users is not null)
        {
            _users.Changed -= OnUserChanged;
        }

        CancellationTokenSource? listening;
        IDisposable[] watches;
        lock (_gate)
        {
            listening = _listening;
            _listening = null;
            watches = [.. _watches];
            _watches.Clear();
        }

        foreach (var watch in watches)
        {
            watch.Dispose();
        }

        listening?.Cancel();
        listening?.Dispose();

        // Every fetch in flight is linked to this, and stops with it: as a cancellation, never an error on the entry.
        if (!_lifetimeToken.IsCancellationRequested)
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
    }

    public Query<TResult> Query<TResult>(
        IQuery<TResult> message,
        QueryOptions? options = null,
        QueryKey? key = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        WatchDeclared(message);

        // No key given means the message IS the key, compared structurally — which is what lets two
        // components asking the same thing share one entry and one request.
        return new Query<TResult>(
            this,
            new QueryTarget(key ?? MessageKey.For(message), DispatchFetch(message), IsPaused: false),
            options ?? QueryOptions.Default);
    }

    public Query<TResult> Query<TResult>(Func<IQuery<TResult>?> message, QueryOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new Query<TResult>(this, new MessageSource<TResult>(message), options ?? QueryOptions.Default);
    }

    public Query<TResult> Query<TInput, TResult>(
        QueryKey prefix,
        Func<TInput> input,
        Func<TInput, CancellationToken, Task<TResult>> fetch,
        QueryOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fetch);
        WatchKeyed(prefix);
        return new Query<TResult>(
            this,
            new InputSource<TInput, TResult>(prefix, input, fetch),
            options ?? QueryOptions.Default);
    }

    public Query<TResult> Query<TResult>(
        QueryKey key,
        Func<CancellationToken, Task<TResult>> fetch,
        QueryOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(fetch);
        WatchKeyed(key);
        return new Query<TResult>(
            this,
            new QueryTarget(key, async ct => await fetch(ct).ConfigureAwait(false), IsPaused: false),
            options ?? QueryOptions.Default);
    }

    public async Task<TResult> Load<TResult>(
        IQuery<TResult> message,
        QueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var settings = options ?? QueryOptions.Default;
        var key = MessageKey.For(message);
        var entry = GetOrAdd(key);
        entry.RequireGcTime(settings.GcTime);

        if (entry.HasData && !entry.IsStale(settings.StaleTime, _time.GetUtcNow()))
        {
            return (TResult)entry.Data!;
        }

        await RunAsync(entry, DispatchFetch(message), settings, cancellationToken)
            .ConfigureAwait(false);
        if (entry.Error is { } error)
        {
            throw error;
        }

        return (TResult)entry.Data!;
    }

    public async Task Warm<TResult>(
        IQuery<TResult> message,
        QueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        try
        {
            await Load(message, options, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A prefetch is a guess about where the user is going. Throwing at the navigation that
            // triggered it would turn a speculative miss into a visible failure; the query that
            // really needs the data will fetch it again and report the failure then.
        }
    }

    public async Task Send(ICommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        await Dispatching.Send(command, cancellationToken).ConfigureAwait(false);
        InvalidateDeclared(command);
    }

    public async Task<TResult> Send<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = await Dispatching.Send(command, cancellationToken).ConfigureAwait(false);
        InvalidateDeclared(command);
        return result;
    }

    public Command<TCommand> Command<TCommand>()
        where TCommand : ICommand => new(this);

    public Command<TCommand, TResult> Command<TCommand, TResult>()
        where TCommand : ICommand<TResult> => new(this);

    public Command Command(params QueryKey[] invalidates)
    {
        ArgumentNullException.ThrowIfNull(invalidates);
        return new Command(this, [.. invalidates]);
    }

    public Subscription<TEvent> Subscribe<TEvent>()
        where TEvent : IEvent =>
        new(this, NotificationTarget<TEvent>(null));

    public Subscription<TEvent> Subscribe<TEvent>(ISubscription<TEvent> subscription)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return new Subscription<TEvent>(this, NotificationTarget<TEvent>(subscription));
    }

    public Subscription<TEvent> Subscribe<TEvent>(Func<ISubscription<TEvent>?> subscription)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return new Subscription<TEvent>(this, new RecordSource<TEvent>(this, subscription));
    }

    public Subscription<T> Subscribe<TInput, T>(
        Func<TInput> input,
        Func<TInput, CancellationToken, IAsyncEnumerable<T>> stream)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(stream);
        return new Subscription<T>(this, new StreamSource<TInput, T>(input, stream));
    }

    /// <summary>
    ///     The subscription knobs the app configured in <c>Rask:Cqrs</c>, or their defaults where nothing did.
    /// </summary>
    internal CqrsExecutionOptions Subscriptions =>
        _dispatcher is LocalDispatcher dispatcher ? dispatcher.Subscriptions : CqrsExecutionOptions.Default;

    /// <summary>What a notification subscription watches: its type and its record, through the dispatcher.</summary>
    internal SubscriptionTarget<TEvent> NotificationTarget<TEvent>(object? subscription)
        where TEvent : IEvent =>
        new(new NotificationIdentity(typeof(TEvent), subscription),
            (admitted, ct) => Watch<TEvent>(subscription, admitted, ct));

    /// <summary>What a function subscription watches: one input, handed to the stream it opens.</summary>
    internal static SubscriptionTarget<T>? StreamTarget<TInput, T>(
        TInput input,
        Func<TInput, CancellationToken, IAsyncEnumerable<T>> stream) =>
        input is null
            ? null
            : new SubscriptionTarget<T>(new StreamIdentity(input), (admitted, ct) => Admit(admitted, stream(input, ct), ct));

    // The dispatcher's own Watch knows when the subscription is admitted — after the policy, after the replay. Any
    // other IDispatcher (a test double) is taken as admitted the moment it is asked.
    private IAsyncEnumerable<TEvent> Watch<TEvent>(
        object? subscription,
        Action admitted,
        CancellationToken ct)
        where TEvent : IEvent
    {
        if (_dispatcher is LocalDispatcher dispatcher)
        {
            return Typed<TEvent>(dispatcher.Watch(typeof(TEvent), subscription, admitted, ct), ct);
        }

        var stream = subscription is ISubscription<TEvent> record
            ? _dispatcher.Subscribe(record, ct)
            : _dispatcher.Subscribe<TEvent>(ct);
        return Admit(admitted, stream, ct);
    }

    private static async IAsyncEnumerable<TEvent> Typed<TEvent>(
        IAsyncEnumerable<IEvent> source,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var notification in source.WithCancellation(ct).ConfigureAwait(false))
        {
            yield return (TEvent)notification;
        }
    }

    private static async IAsyncEnumerable<T> Admit<T>(
        Action admitted,
        IAsyncEnumerable<T> source,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        admitted();
        await foreach (var value in source.WithCancellation(ct).ConfigureAwait(false))
        {
            yield return value;
        }
    }

    private sealed record NotificationIdentity(Type Type, object? Subscription);

    private sealed record StreamIdentity(object Input);

    private sealed class RecordSource<TEvent>(
        SessionQueryClient client,
        Func<ISubscription<TEvent>?> subscription) : ISubscriptionSource<TEvent>
        where TEvent : IEvent
    {
        private bool _asked;
        private ISubscription<TEvent>? _last;

        public bool TryAdvance(out SubscriptionTarget<TEvent>? target)
        {
            var current = subscription();
            if (_asked && Equals(current, _last))
            {
                target = null;
                return false;
            }

            _asked = true;
            _last = current;
            target = current is null ? null : client.NotificationTarget<TEvent>(current);
            return true;
        }
    }

    private sealed class StreamSource<TInput, T>(
        Func<TInput> input,
        Func<TInput, CancellationToken, IAsyncEnumerable<T>> stream) : ISubscriptionSource<T>
    {
        private bool _asked;
        private TInput _last = default!;

        public bool TryAdvance(out SubscriptionTarget<T>? target)
        {
            var current = input();
            if (_asked && EqualityComparer<TInput>.Default.Equals(current, _last))
            {
                target = null;
                return false;
            }

            _asked = true;
            _last = current;
            target = StreamTarget(current, stream);
            return true;
        }
    }

    /// <summary>
    ///     Reads <see cref="LiveAttribute" /> off a query message, so a query that declared what it reads refetches
    ///     when anything in the process writes one.
    /// </summary>
    /// <remarks>
    ///     Attribute metadata on a type the app already references, not member reflection, so the trimmer keeps it —
    ///     the same reason <see cref="InvalidateDeclared" /> is safe on a trimmed WASM publish.
    /// </remarks>
    internal void WatchDeclared(object message)
    {
        // Plural: the attribute allows multiples, so a query that reads two tables names both.
        foreach (var declaration in message.GetType().GetCustomAttributes<LiveAttribute>())
        {
            foreach (var entity in declaration.Entities)
            {
                // The message type, not the entity: this query's key starts with GetOrders, and invalidating
                // typeof(Order) would sail straight past it.
                Watch(entity, message.GetType());
            }
        }
    }

    /// <summary>
    ///     Watches the entity a key names, for a query keyed by the thing it reads rather than by a message —
    ///     <c>QueryKey.For&lt;Order&gt;(…)</c>, a Rask.Data read face. A save of the entity is announced only while a
    ///     page watches it, so this costs an unwatched table nothing.
    /// </summary>
    internal void WatchKeyed(QueryKey key)
    {
        if (key.Parts is [Type entity, ..])
        {
            // The key already starts with the entity, so invalidating it by prefix reaches every For<Order>(…)
            // query at once — every page, every filter.
            Watch(entity, entity);
        }
    }

    /// <summary>
    ///     Refetches everything keyed under <paramref name="invalidates" /> when anything in the process writes an
    ///     <paramref name="entity" />, not just this session. Naming the same pair twice does nothing.
    /// </summary>
    /// <remarks>
    ///     The listener is the session's, opened once and shared, however many queries declared what they read.
    ///     It closes when the session's scope ends and disposes this client.
    /// </remarks>
    /// <param name="entity">The entity whose saves matter.</param>
    /// <param name="invalidates">The key prefix to refetch when one is written.</param>
    internal void Watch(Type entity, Type invalidates)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(invalidates);

        bool start;
        var token = CancellationToken.None;
        lock (_gate)
        {
            var name = entity.FullName ?? entity.Name;
            if (!_live.TryGetValue(name, out var prefixes))
            {
                _live[name] = prefixes = [];
            }

            if (prefixes.Count == 0)
            {
                // Process-wide, so a save anywhere announces the entity while this session reads it.
                _watches.Add(LiveQueries.Watch(name));
            }

            prefixes.Add(invalidates);

            start = _listening is null;
            if (start)
            {
                _listening = new CancellationTokenSource();
                _listeningSince = _time.GetUtcNow();
                token = _listening.Token;
            }
        }

        if (start)
        {
            _ = ListenForChanges(token);
        }
    }

    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "A session's live refresh must never take the session down with it; a stale screen is "
                        + "what a failure here costs, and the next fetch clears it.")]
    private async Task ListenForChanges(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var changed in _dispatcher
                .Subscribe<DataChanged>(cancellationToken)
                .ConfigureAwait(false))
            {
                // A subscription starts with the last value published. That change happened before this listener
                // existed, so the fetch that brought the page up already reflects it — acting on it would cost
                // every page a second request for nothing.
                if (changed.At <= _listeningSince)
                {
                    continue;
                }

                Type[] prefixes;
                lock (_gate)
                {
                    prefixes = _live.TryGetValue(changed.Entity, out var watched) ? [.. watched] : [];
                }

                foreach (var prefix in prefixes)
                {
                    InvalidateUnseen(prefix, changed.Change, changed.At);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The session ended.
        }
        catch (Exception)
        {
            // Swallowed on purpose (see the justification above): the next fetch clears the stale screen.
            return;
        }
    }

    public void Invalidate<TQuery>() => Invalidate(typeof(TQuery));

    public void Invalidate(Type queryType)
    {
        ArgumentNullException.ThrowIfNull(queryType);

        // Told by the session's own save (IDataChanges): the same change its announcement brings the listener above, in
        // whichever order the two arrive, so each query is refetched for it once.
        if (SavedChange.Current is { } saving)
        {
            InvalidateUnseen(queryType, saving.Id, saving.At);
            return;
        }

        Invalidate(MessageKey.ForType(queryType));
    }

    public void Invalidate(QueryMatch match)
    {
        // Prefix by default, one entry when the key said Only() — TanStack's rule, and the reason a key
        // is ordered at all: invalidating ["orders"] should reach every list and every detail beneath it.
        InvalidateWhere(match.Reaches);
    }

    public void Invalidate(Func<QueryKey, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        InvalidateWhere(predicate);
    }

    public void InvalidateAll() => InvalidateWhere(_ => true);

    public void Set<TResult>(IQuery<TResult> message, TResult data)
    {
        ArgumentNullException.ThrowIfNull(message);
        Set(MessageKey.For(message), data);
    }

    public void Set<TResult>(QueryKey key, TResult data)
    {
        var entry = GetOrAdd(key);
        var now = _time.GetUtcNow();
        entry.Succeeded(data, now, entry.Generation, now);
    }

    /// <summary>Dispatches a void command, for a Command that owns the surrounding state.</summary>
    internal Task DispatchCommandAsync(ICommand command, CancellationToken cancellationToken) =>
        Dispatching.Send(command, cancellationToken);

    /// <summary>Dispatches a value-returning command, for a Command that owns the surrounding state.</summary>
    internal Task<TResult> DispatchCommandAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken) =>
        Dispatching.Send(command, cancellationToken);

    /// <summary>
    ///     The cached result for a message, when there is one. Used to snapshot before an optimistic
    ///     edit — the only honest undo is the previous value, since a caller's projection cannot be
    ///     inverted.
    /// </summary>
    internal bool TryGetData<TResult>(QueryKey key, out TResult? data)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var entry)
                && entry.HasData)
            {
                data = (TResult?)entry.Data;
                return true;
            }
        }

        data = default;
        return false;
    }

    /// <summary>Wraps a message as a fetch, so the entry stores the boxed result uniformly.</summary>
    internal Func<CancellationToken, Task<object?>> DispatchFetch<TResult>(IQuery<TResult> message) =>
        async ct => await Dispatching.Query(message, ct).ConfigureAwait(false);

    // The dispatcher of the event in progress, so its handlers get that event's scoped services (a DbContext made for
    // it); the session's own outside any event — a poll, a refetch a write elsewhere set off.
    private IDispatcher Dispatching => Ambient.Services?.GetService(typeof(IDispatcher)) as IDispatcher ?? _dispatcher;

    internal QueryEntry Attach(QueryKey key, Action listener, TimeSpan gcTime)
    {
        var entry = GetOrAdd(key);
        lock (_gate)
        {
            entry.RequireGcTime(gcTime);
            entry.Observe(listener);
        }

        return entry;
    }

    internal void Detach(QueryKey key, Action listener)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var entry))
            {
                entry.Unobserve(listener, _time.GetUtcNow());
            }
        }

        Collect();
    }

    /// <summary>
    ///     Starts a fetch when the entry is missing or stale and none is already running, and returns
    ///     whatever is in flight so a caller that can await does.
    /// </summary>
    internal Task EnsureFreshAsync<TResult>(
        QueryKey key,
        Query<TResult> query,
        CancellationToken cancellationToken)
    {
        if (!query.CanFetch)
        {
            return Task.CompletedTask;
        }

        var entry = GetOrAdd(key);
        lock (_gate)
        {
            if (entry.InFlight is { } running)
            {
                return running;
            }

            if (!entry.IsStale(query.Options.StaleTime, _time.GetUtcNow()))
            {
                return Task.CompletedTask;
            }
        }

        return RunAsync(entry, query.Fetch, query.Options, cancellationToken);
    }

    private Task RunAsync(
        QueryEntry entry,
        Func<CancellationToken, Task<object?>> fetch,
        QueryOptions options,
        CancellationToken cancellationToken)
    {
        TaskCompletionSource completion;
        CancellationTokenSource cancellation;
        lock (_gate)
        {
            // Re-checked under the lock: two components rendering the same query in one frame both
            // reach here, and without this they would both start a request. This is the dedup.
            if (entry.InFlight is { } running)
            {
                return running;
            }

            // Registered BEFORE the work starts, and as a separate completion rather than the work's
            // own task. Starting the fetch first looks equivalent and is not: a fetch that completes
            // synchronously — an already-cached handler, a test double — runs Succeeded, which clears
            // InFlight, and only then does the registration set it to an already-finished task that
            // nothing will ever clear. The entry then looks permanently in flight and the query never
            // refetches again, for the rest of the session.
            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            // Linked, so the fetch is cancelled by the caller, by the session ending, or by the entry losing its
            // last observer — a component unmounting should release the request it started.
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken);
            entry.BeginFetch(completion.Task, cancellation);
        }

        // Started outside the lock: it runs synchronously up to its first await, and both Succeeded
        // and Failed notify observers — which re-renders components, and must not happen while this
        // holds the cache's lock.
        // Outside a Db.Transaction open where it was asked for: the fetch is the cache's, read on a connection of its
        // own, and must not take that transaction's locks at its isolation level (SpawnedWork).
        _ = SpawnedWork.Start(
            static run => run.Client.ExecuteAsync(run.Entry, run.Fetch, run.Options, run.Completion, run.Token),
            (Client: this, Entry: entry, Fetch: fetch, Options: options, Completion: completion, Token: cancellation.Token));
        return completion.Task;
    }

    // A BOUNDED loop inside one attempt, deliberately, rather than letting a failure notify and
    // be re-entered as a fresh fetch. That shape is what produced an unbounded hot retry against
    // an already-unwell server the first time round; the entry's owed-fetch flag exists to stop
    // it, and retrying through the notification path would defeat it again.
    private async Task ExecuteAsync(
        QueryEntry entry,
        Func<CancellationToken, Task<object?>> fetch,
        QueryOptions options,
        TaskCompletionSource completion,
        CancellationToken cancellationToken)
    {
        var attempt = 0;
        while (!await SettleAsync(entry, fetch, options, attempt, cancellationToken).ConfigureAwait(false))
        {
            attempt++;
        }

        completion.TrySetResult();
    }

    // A fetch cancelled because its last reader left can be joined by the next one before it has stopped: that reader waited
    // on a fetch that brings nothing, and nothing else would ask again. So once it has stopped, a watched entry is fetched
    // anew — for as long as the session lives, not for the caller that has gone.
    private void RefetchIfWatched(QueryEntry entry, Func<CancellationToken, Task<object?>> fetch, QueryOptions options)
    {
        if (_lifetimeToken.IsCancellationRequested)
        {
            return;
        }

        lock (_gate)
        {
            if (entry.Observers == 0 || entry.InFlight is not null)
            {
                return;
            }
        }

        _ = RunAsync(entry, fetch, options, CancellationToken.None);
    }

    /// <summary>One attempt: true once the entry is settled, false when it is worth another go.</summary>
    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "Whatever a handler threw belongs on the query as Error, for the component to "
                        + "render. Letting it escape would fault a fire-and-forget task nobody awaits.")]
    private async Task<bool> SettleAsync(
        QueryEntry entry,
        Func<CancellationToken, Task<object?>> fetch,
        QueryOptions options,
        int attempt,
        CancellationToken cancellationToken)
    {
        var generation = entry.Generation;

        // Before the read starts: every write committed by now is in what it brings back.
        var readSince = _time.GetUtcNow();
        try
        {
            object? data;
            // The fetch's own reads — `await Product.Where(…)` — are cancelled with the fetch, with no token passed.
            using (Ambient.Enter(cancellationToken))
            {
                data = await fetch(cancellationToken).ConfigureAwait(false);
            }

            entry.Succeeded(data, _time.GetUtcNow(), generation, readSince);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelled because nothing is rendering this any more, or because the caller
            // asked. Neither is a failure to show: recording it would leave an error on an
            // entry whose next observer would then render it, having done nothing wrong.
            entry.Abandoned(generation);
            RefetchIfWatched(entry, fetch, options);
            return true;
        }
        catch (Exception ex)
        {
            var worthRetrying = options.ShouldRetry ?? QueryOptions.IsWorthRetrying;
            if (attempt >= options.Retry || !worthRetrying(ex))
            {
                entry.Failed(ex, generation);
                return true;
            }

            var backoff = options.RetryDelay ?? QueryOptions.DefaultRetryDelay;
            try
            {
                await Task.Delay(backoff(attempt), cancellationToken).ConfigureAwait(false);
                return false;
            }
            catch (OperationCanceledException)
            {
                entry.Abandoned(generation);
                return true;
            }
        }
    }

    private QueryEntry GetOrAdd(QueryKey key)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var entry))
            {
                entry = new QueryEntry();
                _entries[key] = entry;
            }

            return entry;
        }
    }

    // A change announced process-wide reaches the session that made it too, which has already refetched it through
    // IDataChanges: an entry read after the change committed shows it, and reading it again would cost a second request.
    private void InvalidateUnseen(Type prefix, long change, DateTimeOffset changedAt)
    {
        QueryMatch match = prefix;
        InvalidateWhere(match.Reaches, entry => entry.OwesRefetchFor(change, changedAt));
    }

    private void InvalidateWhere(Func<QueryKey, bool> predicate, Func<QueryEntry, bool>? stillNeeded = null)
    {
        List<QueryEntry> affected;
        lock (_gate)
        {
            affected =
            [
                .. _entries
                    .Where(pair => predicate(pair.Key) && (stillNeeded is null || stillNeeded(pair.Value)))
                    .Select(pair => pair.Value),
            ];
        }

        foreach (var entry in affected)
        {
            entry.Invalidate();
        }

        // Notifying is what makes an invalidation visible: a rendered query re-reads, finds itself
        // stale, and starts the refetch. An entry nothing renders simply stays stale until something
        // does, which is the point of invalidating rather than evicting.
        foreach (var entry in affected)
        {
            entry.NotifyChanged();
        }
    }

    /// <summary>
    ///     Drops every cached result and tells what renders them to read again: the session now acts for another
    ///     user, the same user with other rights, or another tenant, and a list read for the one before is not
    ///     this one's to see — not even while its replacement loads.
    /// </summary>
    internal void Forget()
    {
        QueryEntry[] entries;
        lock (_gate)
        {
            entries = [.. _entries.Values];
            foreach (var entry in entries)
            {
                entry.Forget();
            }
        }

        foreach (var entry in entries)
        {
            entry.NotifyChanged();
        }
    }

    private void Collect()
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            foreach (var key in _entries
                         .Where(pair => pair.Value.IsCollectable(now))
                         .Select(pair => pair.Key)
                         .ToArray())
            {
                _entries.Remove(key);
            }
        }
    }

    /// <summary>
    ///     Reads <see cref="InvalidatesAttribute" /> off the command.
    /// </summary>
    /// <remarks>
    ///     Attribute metadata on a type the app already references, not member reflection, so the
    ///     trimmer keeps it — the same reason attributes survive on a trimmed WASM publish.
    /// </remarks>
    internal void InvalidateDeclared(object command)
    {
        // GetCustomAttributes, plural: the attribute allows multiples so a command can name both the
        // message types it affects and a key prefix, and reading only the first would silently honour one
        // of them.
        foreach (var declaration in command.GetType().GetCustomAttributes<InvalidatesAttribute>())
        {
            foreach (var queryType in declaration.QueryTypes)
            {
                Invalidate(queryType);
            }

            if (declaration.KeyPrefix.Count > 0)
            {
                Invalidate(QueryKey.Of([.. declaration.KeyPrefix]));
            }
        }
    }
}
