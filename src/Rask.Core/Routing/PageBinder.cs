using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Primitives;
using Rask.Core.Diagnostics;
using Rask.Core.Live;

namespace Rask.Core.Routing;

internal static class PageBinder
{
    private static readonly ConcurrentDictionary<Type, BindablePropertyInfo[]> _propertyCache = new();

    private static readonly ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>> _segmentCache = new();

    // The route table the cache was read against: a hot reload that changes a template reads the segments again.
    private static int _cachedFor = -1;

    // What is remembered of a page for as long as the page is: the path it was last bound from, and what each
    // bound property held as the page was built, before any address was written into it — its initializer.
    private static readonly ConditionalWeakTable<Component, BoundPage> _bound = new();

    /// <summary>
    ///     Writes the address into the page's <c>[RouteParam]</c> and <c>[QueryParam]</c> properties, and says
    ///     whether the page now sees another address than it did: a property changed, or the
    ///     <paramref name="path" /> did — <c>/todos</c> and <c>/todos/new</c> are one page with the same
    ///     properties, and still two addresses to whatever reads <c>RouteState.Path</c>.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="values">What the path's segments hold.</param>
    /// <param name="query">The query.</param>
    /// <param name="path">The path, when it is to be told from the one before.</param>
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "Page concrete type's public properties are preserved via the [DynamicDependency] entries " +
                        "emitted by RoutesGenerator into __RaskRoutesRegistry.Init().")]
    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "PropertyType flows into RouteValueParser.TryParse, which expects Interfaces|PublicMethods. " +
                        "PropertyInfo.PropertyType does not carry that DAM annotation by default, but the Roslyn " +
                        "analyser (RASK011) statically guarantees every [RouteParam]/[QueryParam] property type is " +
                        "either string or IParsable<T> — both have their TryParse paths covered by the runtime.")]
    public static bool Bind(Component page, IReadOnlyDictionary<string, string?> values, IQueryCollection query,
        string? path = null)
    {
        var properties = PropertiesOf(page.GetType());
        if (properties.Length == 0 && path is null && values.Count == 0
            && !(_bound.TryGetValue(page, out var earlier) && earlier.FromSegment.Count != 0))
        {
            return false;
        }

        var bound = _bound.GetValue(page, static _ => new BoundPage());
        var anyChanged = bound.MovedTo(path);
        bound.Remember(page, properties);

        for (var i = 0; i < properties.Length; i++)
        {
            var property = properties[i];

            // A page instance is reused across addresses, and each bind starts over from the address: what
            // the new one does not carry goes back to what the page was built with — `= 1` for `?page=`,
            // `= 5` for a `{count?}` left out, and null for the `Guid? Id` of /todos/{id}/edit on the way
            // to /todos, which is what closes the edit dialog.
            var converted = TryRead(page, property, values, query, out var read) ? read : bound.BuiltWith[property.Property];

            var previous = property.Property.GetValue(page);
            if (property.IsQueryParam)
            {
                var wasBound = bound.Held.TryGetValue(property.Property, out var held);
                if (wasBound && Same(property, held, converted) && !Same(property, held, previous))
                {
                    // The address stands where it stood, and the page's own code wrote the member since: a handler, whose word the address follows once
                    // it is done (Written), or OnUpdated, which would else be told the address again by every render and write it again.
                    continue;
                }

                // What the member holds already may have been written by a component on the page, a pager handed the member, and the
                // address followed it: to the page, which nothing told, that is a new address all the same.
                anyChanged |= wasBound && !Same(property, held, converted);
                bound.Held[property.Property] = converted;
                bound.Waiting.Remove(property.Property);
            }

            if (property.ElementType is null)
            {
                anyChanged |= !Equals(previous, converted);
                property.Property.SetValue(page, converted);
            }
            else if (!QueryList.SameElements(previous, converted))
            {
                // A list read anew is another object each time: the elements say whether it changed, and
                // the same elements keep the list the page already holds.
                anyChanged = true;
                property.Property.SetValue(page, converted);
            }
        }

        anyChanged |= BindUnlisted(page, bound, properties, values);
        return anyChanged;
    }

    /// <summary>
    ///     What the page's own code has made of its <c>[QueryParam]</c> members since the address was last written into them,
    ///     as the address says it: null for one to leave out, which is what the page was built with, and an empty one.
    /// </summary>
    /// <param name="page">A page of the route on screen.</param>
    /// <returns>The keys to move, each with the texts it is to hold; empty when nothing was written.</returns>
    internal static List<QueryMove> Written(Component page)
    {
        if (!_bound.TryGetValue(page, out var bound))
        {
            return [];
        }

        var written = WrittenOf(page, bound);
        if (written.Count == 0)
        {
            return [];
        }

        // Another filter, another list: its page starts over, unless the same code said which (`QuerySites.AddPaged`).
        var startOver = QuerySites.StartOver(page.GetType(), written.Select(static property => property.Property.Name).ToHashSet(StringComparer.Ordinal));
        if (startOver.Count > 0)
        {
            foreach (var member in PropertiesOf(page.GetType()).Select(static property => property.Property).Where(member => startOver.Contains(member.Name)))
            {
                member.SetValue(page, bound.BuiltWith[member]);
            }

            written = WrittenOf(page, bound);
        }

        return written.ConvertAll(property => new QueryMove(
            property.BindingName, property.ElementType is not null,
            TextsOf(property, property.Property.GetValue(page), bound.BuiltWith[property.Property])));
    }

    // One written as the address says already — a blank typed after the last word — is put back to what the address holds.
    private static List<BindablePropertyInfo> WrittenOf(Component page, BoundPage bound)
    {
        var written = new List<BindablePropertyInfo>();
        foreach (var property in PropertiesOf(page.GetType()))
        {
            if (!property.IsQueryParam || !bound.Held.TryGetValue(property.Property, out var held))
            {
                continue;
            }

            var value = property.Property.GetValue(page);
            if (Same(property, held, value) || bound.Waits(property, value))
            {
                continue;
            }

            var builtWith = bound.BuiltWith[property.Property];
            if (TextsOf(property, value, builtWith).SequenceEqual(TextsOf(property, held, builtWith), StringComparer.Ordinal))
            {
                property.Property.SetValue(page, held);
                continue;
            }

            written.Add(property);
        }

        return written;
    }

    // Members that are none of the address's and whose setter writes one: what a control over them writes is the address all the same.
    private static readonly ConcurrentDictionary<(Type Page, string Member), string[]> _writes = new();

    internal static void Writes(Type page, string member, string[] writes) => _writes[(page, member)] = writes;

    /// <summary>Whether <paramref name="member" /> is a <c>[QueryParam]</c> of <paramref name="page" />, or writes one: a page the router has bound to an address.</summary>
    internal static bool IsQueryMember(Component page, string member) =>
        _bound.TryGetValue(page, out var bound) && bound.Held.Keys.Any(held => string.Equals(held.Name, member, StringComparison.Ordinal)
            || (_writes.TryGetValue((page.GetType(), member), out var writes) && writes.Contains(held.Name, StringComparer.Ordinal)));

    /// <summary>Whether the control last drawn over <paramref name="member" /> stands in a form that does something with a submit.</summary>
    internal static void StandsInForm(Component page, string member, bool stands)
    {
        if (!_bound.TryGetValue(page, out var bound))
        {
            return;
        }

        foreach (var property in Written(page, bound, member))
        {
            if (stands)
            {
                bound.InForm.Add(property);
            }
            else
            {
                bound.InForm.Remove(property);
            }
        }
    }

    /// <summary>A field of such a form wrote <paramref name="member" />: the address waits for the submit, unless other code writes it.</summary>
    internal static bool HoldsForSubmit(Component page, string member)
    {
        if (!_bound.TryGetValue(page, out var bound))
        {
            return false;
        }

        var held = Written(page, bound, member).FindAll(bound.InForm.Contains);
        held.ForEach(property => bound.Waiting[property] = property.GetValue(page));
        return held.Count > 0;
    }

    /// <summary>The form was submitted: <paramref name="member" />, which waited for it, moves the address.</summary>
    internal static void LetsGo(Component page, string member)
    {
        if (_bound.TryGetValue(page, out var bound))
        {
            Written(page, bound, member).ForEach(property => bound.Waiting.Remove(property));
        }
    }

    // The address's members a write to `member` reaches: itself, or those its setter writes.
    private static List<PropertyInfo> Written(Component page, BoundPage bound, string member)
    {
        var names = _writes.TryGetValue((page.GetType(), member), out var writes) ? writes : [member];
        return [.. bound.Held.Keys.Where(held => names.Contains(held.Name, StringComparer.Ordinal))];
    }

    private static bool Same(BindablePropertyInfo property, object? one, object? other) =>
        property.ElementType is null ? Equals(one, other) : QueryList.SameElements(one, other);

    // Blanks around a text are not part of it, and a text of blanks is none.
    private static string[] TextsOf(BindablePropertyInfo property, object? value, object? builtWith)
    {
        if (Same(property, value, builtWith))
        {
            return [];
        }

        if (property.ElementType is not null)
        {
            return value is IEnumerable elements ? QueryList.Texts(elements.Cast<object?>()) : [];
        }

        return value is not null && RouteValueFormatter.Text(value).Trim() is { Length: > 0 } text ? [text] : [];
    }

    /// <summary>
    ///     The query key the rendering page reads its property <paramref name="member" /> from, and what that property
    ///     held as the page was built (its initializer) — <c>Sort</c> → <c>sort</c> and <c>DriverSort.Name</c>. A
    ///     component that is no page, or a name it has no query parameter of, gives the name in camelCase and no
    ///     initializer.
    /// </summary>
    /// <param name="member">The property's name, as a call site writes it: <c>Sort</c>.</param>
    /// <param name="initial">What the property held as the page was built, when known.</param>
    /// <returns>The query key.</returns>
    internal static string QueryKeyOf(string member, out object? initial)
    {
        initial = null;
        if (LiveRenderContext.RenderOwner(out _) is { } page)
        {
            var properties = PropertiesOf(page.GetType());
            for (var i = 0; i < properties.Length; i++)
            {
                if (properties[i].IsQueryParam && string.Equals(properties[i].Property.Name, member, StringComparison.Ordinal))
                {
                    if (_bound.TryGetValue(page, out var bound))
                    {
                        bound.BuiltWith.TryGetValue(properties[i].Property, out initial);
                    }

                    return properties[i].BindingName;
                }
            }
        }

        return JsonNamingPolicy.CamelCase.ConvertName(member);
    }

    // A segment the page's registered templates did not name in advance — a page bound by an address of a table built
    // after it, or one bound on its own — still fills the property of its name: {X} marks X, wherever it was written.
    // The same rule as a listed one: what the address does not carry goes back to what the page was built with, for a
    // segment left out (its name with no value) and for one an earlier address filled and this one does not name.
    private static bool BindUnlisted(
        Component page, BoundPage bound, BindablePropertyInfo[] properties, IReadOnlyDictionary<string, string?> values)
    {
        var candidates = SegmentPropertiesOf(page.GetType());
        bound.RememberUnlisted(page, candidates);

        var anyChanged = false;
        foreach (var (name, text) in values)
        {
            if (Listed(properties, name) || !candidates.TryGetValue(name, out var property))
            {
                continue;
            }

            object? value;
            if (text is null)
            {
                value = bound.UnlistedBuiltWith[property];
            }
            else
            {
                value = ConvertValue(text, property.PropertyType, property.Name);
                bound.FilledFromSegment(property);
            }

            anyChanged |= !Equals(property.GetValue(page), value);
            property.SetValue(page, value);
        }

        for (var i = 0; i < bound.FromSegment.Count; i++)
        {
            var property = bound.FromSegment[i];
            if (!Names(values, property.Name))
            {
                var value = bound.UnlistedBuiltWith[property];
                anyChanged |= !Equals(property.GetValue(page), value);
                property.SetValue(page, value);
            }
        }

        return anyChanged;
    }

    private static bool Names(IReadOnlyDictionary<string, string?> values, string name) =>
        values.Keys.Any(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase));

    private static bool Listed(BindablePropertyInfo[] properties, string name)
    {
        foreach (var property in properties)
        {
            if (property.IsRouteParam && string.Equals(property.BindingName, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Whether every page of <paramref name="chain" /> can read the path's <paramref name="values" /> into
    ///     its <c>[RouteParam]</c> properties. A path one of them cannot read is not that route's.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "As Bind: RASK011 guarantees every [RouteParam] property type is string or IParsable<T>.")]
    public static bool CanBind(IReadOnlyList<Type> chain, Dictionary<string, string?> values)
    {
        if (values.Count == 0)
        {
            return true;
        }

        foreach (var page in chain)
        {
            var properties = PropertiesOf(page);
            foreach (var property in properties)
            {
                if (TryGetSegment(property, values, out var text) && text is not null
                    && !RouteValueParser.TryParse(property.Property.PropertyType, text, out _))
                {
                    return false;
                }
            }

            foreach (var (name, text) in values)
            {
                if (text is not null && !Listed(properties, name)
                    && SegmentPropertiesOf(page).TryGetValue(name, out var unlisted)
                    && !RouteValueParser.TryParse(unlisted.PropertyType, text, out _))
                {
                    return false;
                }
            }
        }

        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Page concrete type's public properties are preserved via the [DynamicDependency] entries " +
                        "emitted by RoutesGenerator into __RaskRoutesRegistry.Init().")]
    private static BindablePropertyInfo[] DiscoverProperties(Type type)
    {
        // A segment fills the property of its own name, attribute or not ({Id} → Id); [RouteParam("x")] is a name that
        // differs. A query value only fills a property that says [QueryParam] — a page's other public properties are
        // never settable from a link — under its camelCase name unless it gives one.
        var segments = RouteRegistry.ParameterNamesOf(type);
        var result = new List<BindablePropertyInfo>();
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanWrite || p.SetMethod is not { IsPublic: true } || p.GetIndexParameters().Length != 0)
            {
                continue;
            }

            var routeParam = p.GetCustomAttribute<RouteParamAttribute>(false);
            var queryParam = p.GetCustomAttribute<QueryParamAttribute>(false);
            var fromPath = routeParam is not null || (queryParam is null && segments.Contains(p.Name));
            if (!fromPath && queryParam is null)
            {
                continue;
            }

            result.Add(new BindablePropertyInfo(
                p,
                fromPath,
                queryParam is not null,
                routeParam?.Name ?? queryParam?.Name ?? (fromPath ? p.Name : JsonNamingPolicy.CamelCase.ConvertName(p.Name)),
                fromPath ? null : QueryList.ElementOf(p.PropertyType)));
        }

        return result.ToArray();
    }

    // Every property a segment of its name may fill: public, settable from outside, the page's own (not Component's),
    // and no [QueryParam] — a query value never comes from the path.
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Page concrete type's public properties are preserved via the [DynamicDependency] entries " +
                        "emitted by RoutesGenerator into __RaskRoutesRegistry.Init().")]
    private static Dictionary<string, PropertyInfo> SegmentCandidates(Type type)
    {
        var result = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.SetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0
                && p.DeclaringType is { } declaring && !declaring.IsAssignableFrom(typeof(Component))
                && p.GetCustomAttribute<QueryParamAttribute>(false) is null
                && p.GetCustomAttribute<RouteParamAttribute>(false) is null)
            {
                result.TryAdd(p.Name, p);
            }
        }

        return result;
    }

    private static Dictionary<string, PropertyInfo> SegmentPropertiesOf(Type type) => _segmentCache.GetOrAdd(type, SegmentCandidates);

    private static BindablePropertyInfo[] PropertiesOf(Type type)
    {
        var version = RouteRegistry.Version;
        if (Interlocked.Exchange(ref _cachedFor, version) != version)
        {
            _propertyCache.Clear();
        }

        return _propertyCache.GetOrAdd(type, DiscoverProperties);
    }

    private static bool TryRead(Component page, BindablePropertyInfo property,
        IReadOnlyDictionary<string, string?> values, IQueryCollection query, out object? read)
    {
        // An optional segment left out is under its name with no value: absent, like a key that is not there.
        if (TryGetSegment(property, values, out var segment) && segment is not null)
        {
            read = ConvertValue(segment, property.Property.PropertyType, property.Property.Name);
            return true;
        }

        if (TryGetQueryValues(property, query, out var found))
        {
            if (property.ElementType is { } element)
            {
                return ReadQueryListOrAbsent(page, property, found, element, out read);
            }

            return ReadQueryValueOrAbsent(page, property, found.Count == 0 ? null : found[0], out read);
        }

        read = null;
        return false;
    }

    /// <summary>
    ///     The one rule for a query value: what its property cannot hold — <c>?weightFrom=abc</c> for an
    ///     <c>int?</c> — is read as if the parameter were not in the URL. Links with filters get mailed around
    ///     and edited by hand, so this is a visitor's input and never an exception.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "As Bind: RASK011 guarantees every [QueryParam] property type is string or IParsable<T>.")]
    private static bool ReadQueryValueOrAbsent(Component page, BindablePropertyInfo property, string? text,
        out object? read)
    {
        if (text is null)
        {
            read = null;
            return false;
        }

        if (RouteValueParser.TryParse(property.Property.PropertyType, text, out read))
        {
            return true;
        }

        if (HostMode.IsDevelopmentInScope)
        {
            SayIgnored(page.GetType(), property);
        }

        read = null;
        return false;
    }

    /// <summary>
    ///     The same rule for a list, element by element: <c>?yards[]=3&amp;yards[]=abc&amp;yards[]=2</c> for an
    ///     <c>IReadOnlyList&lt;int&gt;</c> reads <c>[3, 2]</c>, and a key none of whose elements can be read is absent.
    /// </summary>
    private static bool ReadQueryListOrAbsent(Component page, BindablePropertyInfo property, StringValues found,
        Type element, out object? read)
    {
        read = QueryList.Read(found, element, out var leftOut);
        if (leftOut && HostMode.IsDevelopmentInScope)
        {
            SayIgnored(page.GetType(), property);
        }

        return read is not null;
    }

    // Once for a page's parameter, and without the value: that is a visitor's input.
    private static void SayIgnored(Type page, BindablePropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.Property.PropertyType) ?? property.Property.PropertyType;
        RaskDiagnostics.ReportOnce(
            $"query-ignored:{page.FullName}:{property.BindingName}",
            RaskLogLevel.Information, "Rask.Routing",
            () => property.ElementType is { } element
                ? $"Rask routing: {page.Name} left out what it could not read of the query parameter " +
                  $"'{property.BindingName}' — an element that cannot be read as {element.Name} is not in {property.Property.Name}."
                : $"Rask routing: {page.Name} ignored the query parameter '{property.BindingName}' — its value " +
                  $"cannot be read as {type.Name}, so {property.Property.Name} is bound as if it were absent.");
    }

    // The one way a segment is found for a property, for the match (CanBind) and the bind alike: by name,
    // whatever its case. A matched route's dictionary already compares that way and its answer is final,
    // while any other dictionary is read through.
    private static bool TryGetSegment(BindablePropertyInfo info, IReadOnlyDictionary<string, string?> values,
        out string? segment)
    {
        segment = null;
        if (!info.IsRouteParam)
        {
            return false;
        }

        if (values.TryGetValue(info.BindingName, out segment))
        {
            return true;
        }

        if (values.Count == 0 || values is Dictionary<string, string?> { Comparer: var comparer }
            && ReferenceEquals(comparer, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var (key, value) in values)
        {
            if (string.Equals(key, info.BindingName, StringComparison.OrdinalIgnoreCase))
            {
                segment = value;
                return true;
            }
        }

        return false;
    }

    private static bool TryGetQueryValues(BindablePropertyInfo info, IQueryCollection query, out StringValues found)
    {
        found = StringValues.Empty;
        if (!info.IsQueryParam)
        {
            return false;
        }

        // A list is its key repeated with brackets: drivers[]=a&drivers[]=b.
        return info.ElementType is null
            ? TryFind(query, info.BindingName, out found)
            : QueryList.TryFind(query, info.BindingName, out found);
    }

    // By name, whatever its case, and without allocating on the way — this runs for every query property
    // of every bind. Rask's own collection answers from its dictionary, and only another one is walked.
    private static bool TryFind(IQueryCollection query, string name, out StringValues found)
    {
        if (query is QueryCollection known)
        {
            return known.TryGetIgnoringCase(name, out found);
        }

        if (query.TryGetValue(name, out found))
        {
            return true;
        }

        foreach (var (key, value) in query)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
            {
                found = value;
                return true;
            }
        }

        return false;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "targetType originates from PropertyInfo.PropertyType on a [RouteParam]/[QueryParam] " +
                        "property; RASK011 statically requires those types to be string or IParsable<T>, so " +
                        "RouteValueParser.TryParse's IL2060/IL2070 demands are met at runtime.")]
    private static object? ConvertValue(object? raw, Type targetType, string propertyName)
    {
        if (raw is null)
        {
            return null;
        }

        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (raw.GetType() == underlying)
        {
            return raw;
        }

        var asString = raw as string ?? raw.ToString();
        if (asString is null)
        {
            return null;
        }

        if (RouteValueParser.TryParse(targetType, asString, out var value))
        {
            return value;
        }

        throw new RouteBindException(
            $"Failed to bind value '{asString}' to property '{propertyName}' of type '{targetType}'.");
    }

    private sealed class BoundPage
    {
        // What each bound property held as the page was built, before any address was written into it — read once per
        // property, at the first bind that lists it. Keyed by the property, not its place in the list: the list is
        // read again whenever the route table changes (another app's routes registered, a hot reload), and reading
        // the values again then would take what the last address wrote for the initializer. A reference-type value
        // is kept as the object it is: an absent parameter hands the page that same object back.
        public readonly Dictionary<PropertyInfo, object?> BuiltWith = [];

        // What the address last put into each query property: one that holds something else was written by the page's code.
        public readonly Dictionary<PropertyInfo, object?> Held = [];

        // The query properties whose control stands in a form with a submit, and what such a control wrote since the last one.
        public readonly HashSet<PropertyInfo> InForm = [];
        public readonly Dictionary<PropertyInfo, object?> Waiting = [];

        public bool Waits(BindablePropertyInfo property, object? value) =>
            Waiting.TryGetValue(property.Property, out var written) && Same(property, written, value);

        // The same for the properties a segment of their name may fill without the route table naming them, read at
        // the first bind, and the ones an address has filled so far.
        public readonly Dictionary<PropertyInfo, object?> UnlistedBuiltWith = [];
        public readonly List<PropertyInfo> FromSegment = [];
        private bool _unlistedRead;
        private string? _path;

        public void RememberUnlisted(Component page, Dictionary<string, PropertyInfo> candidates)
        {
            if (_unlistedRead)
            {
                return;
            }

            _unlistedRead = true;
            foreach (var property in candidates.Values)
            {
                UnlistedBuiltWith.TryAdd(property, property.GetValue(page));
            }
        }

        public void FilledFromSegment(PropertyInfo property)
        {
            if (!FromSegment.Contains(property))
            {
                FromSegment.Add(property);
            }
        }

        public void Remember(Component page, BindablePropertyInfo[] properties)
        {
            if (BuiltWith.Count == properties.Length)
            {
                return;
            }

            for (var i = 0; i < properties.Length; i++)
            {
                BuiltWith.TryAdd(properties[i].Property, properties[i].Property.GetValue(page));
            }
        }

        // The first address a page is bound from is where it starts, not a move.
        public bool MovedTo(string? path)
        {
            if (path is null || string.Equals(_path, path, StringComparison.Ordinal))
            {
                return false;
            }

            var moved = _path is not null;
            _path = path;
            return moved;
        }
    }

    /// <summary>A key of the address and the texts it is to hold; none takes it out.</summary>
    internal readonly record struct QueryMove(string Key, bool IsList, string[] Texts);

    private readonly record struct BindablePropertyInfo(
        PropertyInfo Property,
        bool IsRouteParam,
        bool IsQueryParam,
        string BindingName,
        Type? ElementType);
}
