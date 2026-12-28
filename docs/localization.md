# Localization

Ship your app in more than one language: dates and numbers in the visitor's format, text in their
language, and `<html lang>` that tells the truth.

Every scaffolded app already ships one language, English, listed in `appsettings.json` under
`Rask:Cultures`. Adding a second is an entry in the list that is already there:

```jsonc
{
  "Rask": {
    "Cultures": [ "en", "hu" ]   // the first is the default; add one to ship another
  }
}
```

The object form takes the other settings beside the list:
`"Cultures": { "SupportedCultures": [ "en", "hu" ], "DefaultCulture": "hu" }`.

The first entry is the default a visitor falls back to. **That list is where languages are configured** —
there is no CLI flag for it, because the file is where the answer lives and stays
([#854](https://github.com/pal-tamas/rask/issues/854)). In the environment it is one variable per entry
(`Rask__Cultures__0=en`).

A `configureCulture` callback on `AddRask` still works and runs after the section. The list is appended to
rather than replaced, so a language added in code joins the configured ones:

```csharp
builder.AddRask(configureCulture: c => c.SupportedCultures.Add(Culture.Hu));
```

An app written in **one** language lists only it — the language is the default, so every request renders in it
whatever the browser asks for, and the kit's texts and a form's validation messages come from that language's catalog
(`Rask.Ui` ships Hungarian):

```jsonc
"Rask": { "Cultures": [ "hu" ] }
```

Program.cs says nothing (`RaskApp.Create(args).Run<App>()`, or `builder.AddRask()` on a host wired by hand).
Code can override it — `builder.AddRask(culture: Culture.Hu)` joins the list and becomes the default, and on
`RaskApp` `app.Configure(c => c.Cultures.Add(Culture.Hu))` does the same — but needs not.

A value object's rules, a field required by its type and a save past a column's length speak Hungarian too
([below](#a-value-objects-messages)).

### A culture is a `Culture`

In code a language is a `Rask.Values.Culture`, never its tag as a string: `Culture.Hu`, `Culture.En`, `Culture.EnGB`,
`Culture.PtBR`, `Culture.ZhHant` — the language capitalised, then its script or region as BCP 47 writes it, with no
dash. The members are generated from Unicode CLDR (every locale of the languages it covers, and the one each means by
default: `Culture.EnUS`, `Culture.HuHU`), so a typo does not compile:

```csharp
builder.AddRask(culture: Culture.Hu);                       // AddRask takes a Culture? — there is no string overload
app.Configure(c => c.Cultures.Add(Culture.EnGB));          // RaskAppOptions.Cultures is an IList<Culture>
builder.AddRask(configureCulture: c =>
{
    c.SupportedCultures.Add(Culture.Hu);                   // SupportedCultures, SupportedUICultures: IList<Culture>
    c.DefaultCulture = Culture.Hu;                          // DefaultCulture: Culture?
});

var read = Culture.Of("en-gb");                             // a tag from a file, any case; refused with InvalidCulture
_ = (read.Tag, read.Language, read.Info);                   // "en-GB", "en", the CultureInfo
```

`Culture.TryOf` answers false instead of refusing; System.Text.Json writes a culture as its tag (`"en-GB"`).
`appsettings.json` is unchanged — `"Rask": { "Cultures": [ "hu", "en-GB" ] }` binds to the same lists — and a tag CLDR
has no culture of stops the start naming its index and value: `Rask:Cultures:1 is "xx", which is no culture Unicode
CLDR has data for`. Writing the tag where a `Culture` is taken (`AddRask(culture: "hu")`) is
[RASK377](diagnostics.md#rask377), whose quick-fix (Fix all too) writes `Culture.Hu`.

**Naming a culture in code carries its data.** The Rask source generator finds every `Culture.X` an assembly names and
embeds that language's CLDR data into it — its country and currency names, lists and relative times — so
`AddRask(culture: Culture.De)` is all a German app says. A library carries what it names itself; a language the build
already embeds (`<RaskCldrLanguages>`, or the languages of `Rask:Cultures` the build reads out of `appsettings.json`) is
not embedded twice; an app that names no culture anywhere carries English. A culture the app supports but carries no
data for — named only in the environment (`Rask__Cultures__1=de`), say — fails the start:

```text
The app supports "de", but carries no CLDR data for it — its country and currency names, lists and relative times
would be bare codes. Name it in code (Culture.De), in Rask:Cultures, or in <RaskCldrLanguages>.
```

Inside a component, `Culture` is the visitor's culture, and it is a `Culture` too — so `Culture.Hu` names Hungarian there
as it does in `Program.cs`, and `Culture == Culture.HuHU` asks whether the page is in Hungarian. Its `.Info` is the
`CultureInfo` the page formats with (see [Reading the culture in a component](#reading-the-culture-in-a-component)).

A browser (WebAssembly) app lists them in the same section, read by its **build** — see
[WebAssembly apps](#webassembly-apps).

Until you add a second, **nothing changes**: `<html lang="en">`, no `dir` attribute, and no cost on
the render path.

## The app home region

**One declaration drives everything.** `"Cultures": [ "hu", "en", "de" ]` says two things, and Rask keeps them
apart:

| | Follows | What |
| --- | --- | --- |
| **Display** | the visitor's language, at run time (`RaskCulture.Current`) | text, validation messages, number/date/money formats, lists, relative time, the calendar's first day, alphabet headers, `<html lang>` — switched live, saved on the account |
| **Data** | the app's own language and its **home region**, fixed (`RaskCulture.App`, `RaskCulture.HomeRegion`) | the time zone (`Clock.Zone`), the region a phone or tax number is read in when none is given; the database's collation and a bare `OrderBy` (the app's language) |

The home region is the country of the **first** entry (its `DefaultCulture`, or the first language named in code,
when one is set):

```csharp
Country home = RaskCulture.HomeRegion;   // "hu-HU" → HU
```

A tag that names its country is that country (`hu-HU` → HU, `en-GB` → GB). A bare language is the country Unicode
CLDR's likely subtags write it in: `hu` → HU, `de` → DE, `en` → US, `pt` → BR, `zh-Hant` → TW. An area is its
language's (`es-419` → ES). A tag CLDR knows no country for (`"xx"`) fails the start, asking for one (`"xx-HU"`). An
app that names no language is English's, US.

It is the **app's, never the visitor's**: a request rendered in English still reads HU. The same on the server, in
the browser, and in a test, which reads `Rask:Cultures` beside it as the app starts.

### The time zone comes from it

With no `"TimeZone"` named, the app's wall clock is the one zone its home region keeps (`hu` → `Europe/Budapest`,
`de` → `Europe/Berlin`, CLDR's primary zone where a country keeps more than one but names one — Spain, Portugal,
China). `Clock.Today`, `Format.Moment`, the pickers and a database that keeps the wall clock (`"StoredTimes": "Local"`)
read it. **Rask never takes the machine's zone, nor the browser's**: an app that names no language runs on UTC.

A home region of several zones — the US, Russia, Brazil, Australia, Canada, Mexico, … (`en` is the US) — has none to
take, so the app names it:

```jsonc
"Rask": {
  "Cultures": [ "en" ],
  "TimeZone": "America/New_York"   // the US keeps several; "hu", "de", "en-GB" need no line
}
```

A server fails as it starts, listing the region's zones; a browser app's **build** fails (it reads the same file). An
explicit zone always wins, at every level: `"TimeZone"` in appsettings.json (`Rask__TimeZone`), `AddRask(timeZone: …)`,
`c.TimeZone` on a `RaskApp`, and `host.UseTimeZone(…)` in a browser app — whose build then wants
`<RaskHomeZoneCheck>false</RaskHomeZoneCheck>`, or the same `"TimeZone"` in the file. `rask new` writes only
`"Cultures"`, plus `"TimeZone"` where the first language's country keeps several zones (`en`, so a new app names
`America/New_York` — or the zone `rask new --time-zone Europe/London` names; change it, or drop it with a single-zone
first language).

**A browser app that names its zone only in code.** The build reads appsettings.json, not `Program.cs`, so it cannot
see `host.UseTimeZone("America/Chicago")`. Where the first language's country keeps several zones and the zone is named
only there, switch the build's check off in the app's project file — the zone named in code is then the one the app runs
on, and a start with none named still fails:

```xml
<PropertyGroup>
  <RaskHomeZoneCheck>false</RaskHomeZoneCheck>
</PropertyGroup>
```

Naming the zone in appsettings.json (`"TimeZone"`) instead needs no switch, and is what `Program.cs holds no
configuration` asks for.

The region and zone tables are CLDR's: the zones (`windowsZones`, `primaryZones`, the `bcp47` time zone ids for today's
IANA names) followed daily by `scripts/upstream/cldr-money.py`, a language's likely country by the one likely-subtags
table `CldrData` reads too (`likelySubtags`, `scripts/upstream/cldr-supplemental.py`).

## How a visitor's language is chosen

| Order | Source | Notes |
|---|---|---|
| 1 | `?culture=hu` | An explicit act. Also remembered, so a shared link sticks |
| 2 | the culture cookie | A choice they made earlier |
| 3 | `Accept-Language` / `navigator.languages` | What their browser says they read |
| 4 | your first `SupportedCultures` entry | The default |

A request for a language you ship in another region still works: `hu-HU` is served by `hu`, and `hu` is
served by a supported `hu-HU`. A language you do not ship falls through to the default rather than
being honoured.

**The language is settled before the first render**, on both hosts. That matters more than it sounds:
by the time script could read `navigator.language`, the page has already painted — and if it painted in
the wrong language the visitor would watch it change.

### Why the URL has no language in it — by default

`/products/42` is the same page for everyone. That is a deliberate trade:

- a pasted link works for whoever opens it, in *their* language
- the router, the generated `Url()` / `Go()` helpers and every route value stay culture-neutral
- nothing in your app has to thread a culture through link generation

The cost is that a search engine sees one language per page. A site that wants every page indexed in
every language turns on [a URL per language](#a-url-per-language).

### The cookie

Rask reads and writes **ASP.NET's own** `.AspNetCore.Culture` cookie, in ASP.NET's own format. So an
app that also calls `UseRequestLocalization()` for its non-Rask endpoints, or that shares a host with
MVC, agrees with them rather than holding a second, conflicting preference.

It is deliberately readable from script — the WASM host reads it before the runtime boots, to stamp
`lang`/`dir` on the document — so it carries a language tag and never anything else.

A choice made with `Set` is written by `Rask.Web.CookieCulturePersistence`, through `document.cookie`
(`Document.SetCookie`), so it is remembered over plain HTTP too. Both hosts register it, so there is nothing to
write; register your own `IRaskCulturePersistence` first to store the choice elsewhere.

## A URL per language

A site that ships its pages in several languages and wants each indexed in each — a brochure site, a docs
site, a Server app, anything [prerendered](prerendering.md) for a static host — puts the language in the URL.
It works the same on both hosts:

```jsonc
// appsettings.json — a Server app (RaskApp or AddRask) and a WebAssembly app alike
{
  "Rask": {
    "Cultures": { "SupportedCultures": [ "hu", "en", "de" ], "UrlPrefix": true }
  }
}
```

or in code — `builder.AddRask(configureCulture: c => c.UrlPrefix = true)` on a Server host wired by hand,
`host.UseCulture(c => c.UrlPrefix = true)` in a WebAssembly app's `Program.cs`.

| Page | `hu` (the default) | `en` | `de` |
| --- | --- | --- | --- |
| home | `/` | `/en` | `/de` |
| about | `/rolunk` | `/en/rolunk` | `/de/rolunk` |

The default language lives at the root and every other one under its tag. The slug is the same in every
language — a page still declares its route once, `[Route("/rolunk")]`, and answers all three.

**The URL decides the language, and nothing renegotiates it.** A deep link opens in the language it names,
whatever the visitor's cookie or browser says, so a German browser on `/rolunk` reads Hungarian rather than
watching the page change language under an address that did not. Negotiation (`?culture=`, the cookie,
`Accept-Language` / `navigator.languages`) is asked only when a visitor arrives at the bare root `/`, and its
answer is a redirect to that language's root (`/en` — a `302` from a Server app) — never a deep link. A Server
session rebuilt after a restart, and a page printed with `Pdf.From`, are in the language of their address too.

**Links keep the language of the page they are on.** `Routes.About()` on `/en/contact` is `/en/rolunk`, with
nothing threaded through. A language switcher asks for another one:

```csharp
public sealed partial class LanguageMenu(RouteState route) : Component
{
    protected override Component Render() =>
        Nav[
            Ui.Link.Href(route.In("hu"))["Magyar"],   // this page, in Hungarian: /rolunk
            Ui.Link.Href(route.In("en"))["English"],  // /en/rolunk
            Ui.Link.Href(route.In("de"))["Deutsch"]   // /de/rolunk
        ];
}
```

`route.In("de")` is the page being shown, with its query, in German; another page in German is
`Routes.Contact().In("de")`. Following either switches the session's language and remembers it in the cookie,
so the visitor's next visit to `/` lands in German too. A language the app does not ship is the root's. On a
Server app the switch is a live navigation like any other: the page repaints in German over the socket, and a
navigation the page makes itself (`Routes.Contact().Go()`) keeps the prefix it is on.

Each page names its other languages for a crawler: its `<html lang>`, a `canonical` to itself, and `hreflang`
alternates for every language plus `x-default` (the root's) — unless the page declares its own. A Server app
writes them into every page it serves, against the origin the request arrived at (what `AllowedHosts` and the
forwarded headers made of it). A [prerendered](prerendering.md#one-page-per-language) WebAssembly app writes every
page once per language, each in its own, with the same links and the same alternates in `sitemap.xml`.

## Translating your text

Put a catalog per language in `Resources/`:

```jsonc
// Resources/Strings.en.json — the neutral catalog defines which keys exist
{
  "AppTitle": "Welcome",
  "Greeting": "Hello, {name}!",
  "Home": { "Title": "Dashboard" }
}
```

```jsonc
// Resources/Strings.hu.json
{
  "AppTitle": "Üdvözöljük",
  "Greeting": "Szia, {name}!",
  "Home": { "Title": "Irányítópult" }
}
```

They compile into real members:

```csharp
Div[
    H1[Strings.Home.Title],
    P[Strings.Greeting(user.Name)]
]
```

**A typo is a compile error.** `Strings.Greetng(...)` is CS0117 and the wrong number of arguments is
CS1501 — at the call site, before anything runs. Nothing renders a bare key to a user.

> A string is text wherever a child goes: `P[Strings.Greeting(name)]`, a bare child, `Text.Value(...)` and
> `Text[Strings.Greeting(name)]` all render the same encoded words.

### Placeholders

`{name}` takes `object?`. `{count:int}` makes it typed. `{price:decimal:C}` adds a format specifier,
applied in the visitor's culture.

Names, not positions, because **other languages reorder arguments**:

```jsonc
{ "M": "{a} then {b}" }     // en
{ "M": "{b} majd {a}" }     // hu — fine, the same names
```

What is not fine is a different *set* of names: that throws `FormatException` when a Hungarian visitor
first sees the string, so it is [RASK051](diagnostics.md#rask051), an error at build time.

### Counts

A count is dynamic, so "write two keys and pick one" breaks the moment a language has three categories
— and Polish, Russian, Czech and Arabic all do. Write a plural set:

```jsonc
{ "Cart": { "$plural": "count", "one": "{count} item", "other": "{count} items" } }
```

```csharp
Span[Strings.Cart(basket.Count)]
```

Each language supplies the categories **it** distinguishes:

```jsonc
// Resources/Strings.pl.json — Polish, and correctly no "other"
{ "Cart": { "$plural": "n", "one": "{n} plik", "few": "{n} pliki", "many": "{n} plików" } }
```

Polish integers never select `other`; CLDR routes the residual to `many`. A language whose grammar Rask
does not carry is a build error naming it — better than silently applying English rules and shipping
text that reads as broken to every native speaker.

### Missing translations

A key you have not translated yet is a **warning** ([RASK052](diagnostics.md#rask052)) and falls back
to the neutral text, so the page still works. Gate a release on complete translations by promoting it:

```ini
# .editorconfig
dotnet_diagnostic.RASK052.severity = error
```

Or silence it with `= none` while translation is in progress.

<!-- demo:localization-formats -->

## Reading the culture in a component

```csharp
public sealed partial class Receipt : Component
{
    protected override Component Render() =>
        Div[
            P[Total.ToString("C", Culture)],
            P[IssuedOn.ToString("d", Culture)]
        ];
}
```

`Culture` is the visitor's, for formatting: a `Culture` like every other (`Culture.Tag` is `"hu-HU"`). A `Culture` is an
`IFormatProvider`, so it goes straight into `ToString`, `string.Format` and `StringBuilder.AppendFormat`; `.Info` is the
`CultureInfo` for an API that takes only that. `UICulture` is the language their text is in, a `Culture` too
(`UICulture.Tag` is `"hu"`). `IsRightToLeft` answers the layout question.

**A language alone formats as its main country.** `Rask:Cultures: ["en", "hu"]` names languages, and a language alone
(a .NET *neutral* culture) names no country and so no currency — `{price:C}` would write `¤19.99`. So while a page
renders, and while a handler runs, `Culture` and `CultureInfo.CurrentCulture` are the language's main country's culture,
the one `CultureInfo.CreateSpecificCulture` names: `en` formats as `en-US` (`$19.99`, `11/11/2026`), `hu` as `hu-HU`
(`19,99 Ft`). `UICulture`, `<html lang>`, the URL's language and the remembered cookie stay the language you
configured. Name a country yourself (`"en-GB"`) and it is used as it is.

Reading any of them tells the render cache this component depends on the culture, so a language switch
repaints it. **That is why you should read `Culture` rather than `CultureInfo.CurrentCulture`** — the
ambient value is pinned to the same culture during a render, so it formats correctly, but the cache
cannot see that you read it.

## Dates, numbers and text order

Three things every page of a one-language app writes the same way, each said once.

**The clock on the wall.** Time in Rask is always UTC — `Clock.Now`, every `Moment`, every column. The people using the
app read it in their own zone: name it once, and it is where a moment is shown (`Format.Moment`, the `Ui` tables,
facts, pickers, an Excel export), taken in (`FromLocal`, a picker's input) and given its day (`Clock.Today`, `moment.Day`):

```jsonc
"Rask": { "TimeZone": "Europe/Budapest" }   // appsettings.json: a RaskApp and a hand-wired AddRask() both read it
```

```csharp
host.UseTimeZone("Europe/Budapest");        // a browser (WebAssembly) app, which has no configuration at run time
```

Code may override it on the server (`AddRask(timeZone: …)`, a RaskApp's `c.TimeZone`), but needs not.

| Before | After |
| --- | --- |
| `DateTime.Now`, `TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone)` to compute with | `Clock.Now` (UTC) |
| `DateOnly.FromDateTime(…that…)` | `Clock.Today` |
| `TimeZoneInfo.ConvertTime(moment, zone).ToString(…)` to show it | `Format.Moment(moment)` |
| a local time typed or read from a device | `FuelingMoment.FromLocal(local)` (or `FromLocal(local, deviceZone)`) |
| `DateTimeOffset.Parse(text, CultureInfo.InvariantCulture)` then that, for text from a file or an API | `FuelingMoment.Parse(text)` — a `Moment` value object's ([reading one from text](domain.md#declared-from-a-base-record)) |

There is no "wall-clock now" to compute with: `Clock.Today` and everything shown follow `Clock.Now`, so a test's
`Clock.Fake(at: …)` freezes them too, across a change to or from summer time. `Clock.Zone` is the zone itself. Without a
zone named, it is the machine's (in a browser app, the browser's). A zone the machine does not know fails
the line that named it; a container image needs its `tzdata` package (the template images have it).

**The reader's own clock, and where they connect from.** One app zone is right when everyone is in one country. When
they are not, inject `Reader` (or ask `Current.Service<Reader>()`): its `TimeZone` is the zone the reader's browser
names — the server runtime keeps the IANA id (`Intl…resolvedOptions().timeZone`) in a `rask-tz` cookie before it
connects, and every request and live connection after carries it — and until the browser has said it (the very first
page a visitor opens, a request from no browser) it is `Clock.Zone`. `KnowsTimeZone` says which. In a browser app it is
the browser's from the start.

```csharp
public sealed partial class DayPicker(Reader reader) : Component
{
    protected override Component Render() => Span[reader.Today.ToString("d", Culture)];   // today on the reader's calendar
}
```

| Member | What it is |
| --- | --- |
| `TimeZone`, `KnowsTimeZone` | the reader's zone, or `Clock.Zone` until their browser says it |
| `Now`, `Today` | the app's clock (its `TimeProvider`; `Clock.Fake` freezes it) on the reader's wall |
| `Address` | the address they connect from — the visitor's behind a proxy only when its headers are trusted (`Rask:BehindProxy`); in a live session the address of its current connection; null in a browser app |
| `Network`, `Reader.NetworkOf(address)` | what to count them by in a throttle or a quota: the IPv4 address, or the `/64` of an IPv6 one |

A live session has one `Reader`, which every event of the session shares; it takes the zone and address of each
connection that attaches to it. A plain request (an endpoint, a form post) has its own.

**Values for a person to read.** `Format` writes in the visitor's culture, and marks the component as depending on it
as `Culture` does:

```csharp
Td[Format.Day(order.Placed)]        // 2026. 10. 09.        10/9/2026
Td[Format.Moment(fueling.At)]       // 2026. 10. 09. 09:05  10/9/2026 9:05 AM (a 24-hour hour always in two digits)
Td[Format.Number(litres)]           // 1 764,6              1,764.6   — no column padding zeros
Td[Format.Number(amount, 2)]        // 1 764,60             1,764.60
Td[Format.Number(litres, atMost: 2)] // 1 764,6 (1764.604)  1,764.6   — rounded, at most two places
Td[Format.Money(total)]             // 1 200 Ft · 1 764,6 Ft  $1,200 · $1,764.6
Td[supply.Price]                    // 1 764,60 € · 44 514 Ft  €1,764.60 · Ft 44,514   (a Money)
```

`Format.Money(amount)` writes a bare `decimal` in the culture's own currency, at most two places, rounded half away
from zero, with no padding zeros — `1 200 Ft`, not `1 200,00 Ft`. A language alone is read as its main country's
(`hu` as Hungary, `en` as the United States), so `"hu"` writes `Ft` and `"en"` writes `$`.

Money of a named currency is a [`Money`](domain.md#money-prices-and-vat): `money.ToString()`, `$"{money}"` and
`Format.Money(money)` write it with Unicode CLDR's sign for the visitor's language (the narrow one where the language
has it: `€`, `Ft`, `$`) and the places CLDR writes the currency in (its cash digits where it has them: HUF and CZK
whole, EUR two), where and how the culture writes an amount. The names and signs are CLDR's for the app's own
languages only — the languages of `Rask:Cultures`, those the code names (`Culture.Hu`), or
`<RaskCldrLanguages>en;hu</RaskCldrLanguages>` in the project — embedded into the app at build, so a server and its
browser half write the same text and a browser downloads only its own languages. A supported language with no data
fails the start ([above](#a-culture-is-a-culture)). CLDR follows its upstream by itself (`scripts/upstream/cldr-money.py`).

The same languages carry CLDR's words around values, embedded beside the money data as `<language>.text.json`
(`scripts/upstream/cldr-text.py`): list patterns, relative times, compact numbers, date intervals, unit names, language
names and quotation marks; and the supplemental tables every app can trim (`Cldr*.g.cs`, `scripts/upstream/cldr-supplemental.py`):
week data, territory containment (the EU), likely subtags, measurement systems and unit preferences, currency cash
rounding and Latin-ASCII folding. The framework reads them through one internal loader; formatting APIs on top of them
arrive one at a time.

A UTC moment — a `DateTimeOffset`, or a `DateTime` of kind `Utc` — is written as the wall clock showed it; an
unspecified `DateTime` is a wall-clock time already and is written as it is.

> An app with a `Format` class of its own keeps working while its namespace encloses the page; where it is imported
> with a `using` beside `Rask`, the two are ambiguous (CS0104) — delete the app's, or name it.

**Text in the language's order.** The app's culture alone decides how its text is ordered and compared — the one
`Rask:Cultures` names first (`DefaultCulture`, else the first language; overridden in code by `AddRask(culture: Culture.Hu)`,
a `RaskApp`'s `c.Cultures` or WebAssembly's `UseCulture`), and **English** when the app names none. There is nothing to say anywhere else:

```csharp
var page = await Driver.OrderBy(d => d.Name).ToListAsync();   // in the database, in Hungarian
var rows = drivers.OrderBy(d => d.Name).ToList();             // in memory, in Hungarian too
```

It is case aside, accents kept apart, in the language's alphabet: Hungarian puts `Á` with `A` (after it on a tie), `Cs`
after every `Cu`, `Dzs` after `Dz`, `Gy`, `Ly`, `Ny`, `Sz`, `Ty` and `Zs` after their first letter, `Ö`/`Ő` after
every `O`, and a doubled letter as two (`kassza` after `kasza`) — where an ordinal sort puts every accented letter
after `Z`. **In the database** every text column of SQLite and PostgreSQL is created in the language's collation, and
on SQL Server `UseRaskSqlServer` writes it into each text `ORDER BY` of a database made before (see
[Data](data.md#app-wide-model-rules-one-iraskmodel) for each database, and what SQL Server's equality keeps). **In
memory** a bare `OrderBy` reads the current culture, and Rask makes the app's culture the process's default as the
host starts (`CultureInfo.DefaultThreadCurrentCulture`/`UICulture`; on the server the formatting one is the language's
country, `hu-HU`), so a job, a handler and a page order alike. A job, an outbox handler and a queued mail run in it
whatever flow enqueued them — they have no visitor — and an app's tests begin in it with no host started
([testing](testing.md#time-and-text-as-the-app-keeps-them)). `RaskCulture.App` is that culture.

A render is still in the reader's culture: in a one-language app it is the app's, and in an app of several languages
the page writes dates and numbers in the visitor's while the database orders in the app's. `TextOrder` names an order
on purpose — a picker's rows (`Ui.Select`, `Ui.Autocomplete`) are in `TextOrder.App`, as the database's are:

```csharp
var names = drivers.Select(d => d.Name).Order(TextOrder.App);       // the app's language, said out loud
var mine  = drivers.Select(d => d.Name).Order(TextOrder.Current);   // the visitor's language
var rows  = rows.OrderBy(r => r.Name, TextOrder.In("de"));          // another one
```

A language Rask cannot order alike on SQL Server, PostgreSQL and SQLite (one SQL Server has no `_100_` collation of,
such as Japanese) is refused as the database is configured, naming the languages it can.

## What stays culture-neutral, on purpose

These are **wire formats**, not display formats, and they do not follow the visitor:

- `<input type="date">` and `type="number"` values — the HTML5 wire format is fixed, and **the browser
  localizes the display itself** (a number bound to a *text* field is the reader's, shown and read in their
  culture: [Forms](forms-validation.md))
- route values and generated URLs
- reconciliation keys, DOM event payloads, and anything else crossing the socket

If you are formatting a value to send somewhere rather than to show someone, pass
`CultureInfo.InvariantCulture` explicitly.

## Switching language at runtime

```csharp
public sealed partial class LanguageMenu(IRaskCulture culture) : Component
{
    protected override Component Render() =>
        Select.Value(culture.UICulture.Name).OnChange(name => culture.Set(name))[
            culture.Supported.Select(c => Option.Value(c.Name)[c.NativeName])
        ];
}
```

`Set` switches the session, remembers the choice, and repaints. No reload.

In an app with [a URL per language](#a-url-per-language) the switcher is links instead — `route.In("de")` —
because there the address is the language: `Set` alone would leave the URL saying another one, and the next
navigation would put the URL's language back.

**No template scaffolds this, deliberately** ([#854](https://github.com/pal-tamas/rask/issues/854)).
A new project starts with English in `Rask:Cultures`; adding a language is another
entry there. That is the whole configuration surface — there is
no `--culture` flag, because a flag would only restate what the file already says, and it would say it
once at scaffold time while the file goes on being the truth.

*Where* a language control belongs in your chrome is a different question, and it is a design decision
about your app rather than wiring — the same line the styling decisions sit on. So a
scaffolded app negotiates language correctly out of the box, and a visitor can be *sent* to a language
by link, but there is no affordance for choosing one until you add the component above.

That is worth stating rather than leaving to be discovered: negotiation working end to end reads very
much like a switcher being present somewhere. `RaskCultureNegotiator.TrySelect` is kept separate from
`Negotiate` precisely so an explicit pick is honoured regardless of `UseQueryString`, which is what
keeps the menu above at ten lines instead of a feature.

## When no culture is configured

Culture support is off until `SupportedCultures` has an entry, and "off" means **English**: `<html lang="en">`,
and every date and number formatted in `en`. Both hosts keep that promise to the first HTML they send:

- **Server**: the first response and every live render run in the server process's culture — the same one,
  so a page never changes language once it is live. Set the process culture (or configure a language) if
  that is not the one you want; `UseRequestLocalization()` reaches only the first response, never the
  socket, so it is not a way to pick one.
- **WebAssembly**: the .NET runtime starts in the *browser's* locale and the prerender in the *publishing
  machine's*, neither of which is the page's. So the host pins `CultureInfo.CurrentCulture`,
  `CurrentUICulture` and both thread defaults to `en` before the first render, and the prerender does the
  same before the first page. A Hungarian browser therefore reads "October 2026", as the baked page did,
  rather than "2026. október" under English labels. Without ICU (`RaskGlobalization` off) the pin is the
  invariant culture, which is what such an app formats in anyway.

To format in the visitor's language, configure it — `Rask:Cultures`, or `host.UseCulture(c => …)` — and the
session's culture takes over: the browser is pinned to the negotiated culture before the first render, and the
prerender bakes every page in the app's default culture, `<html lang>` included, whatever the publishing
machine's locale.

## Right-to-left

A right-to-left culture emits `dir="rtl"` on `<html>`; everything else emits no `dir` at all, because
left-to-right is HTML's default. Use logical CSS properties (`margin-inline-start`, not `margin-left`)
and the layout follows.

## WebAssembly apps

A browser app has no configuration at run time, so its **build** reads `Rask:Cultures` instead, from:

| App | File |
| --- | --- |
| `wasm` (standalone) | `wwwroot/appsettings.json` |

```jsonc
// wwwroot/appsettings.json — published with the app, so anyone can read it: no secrets here
{
  "Rask": {
    "Cultures": [ "en", "hu" ]
  }
}
```

The list is baked into the bundle and in force before the first render and in the prerender, and
`host.UseCulture(c => …)` in `Program.cs` still adds to it, or sets the rest of the options. `"TimeZone"` beside it is baked
the same way, and with none the app's wall clock is its [home region's](#the-time-zone-comes-from-it) — never the
browser's zone. Because the build
reads it, a change needs a rebuild, and an environment variable on a hosted app's server
(`Rask__Cultures__1=hu`) reaches the server half only. Another file is named with
`<RaskAppSettings>path/to/appsettings.json</RaskAppSettings>`.

The cookie and the query key are the ones the options name (`CookieName`, `QueryKey`), on both hosts.

## WASM and ICU

A WASM app needs culture data (ICU) to format a language, and it is the one part of this feature you can
measure on the download. So **the build ships it when `Rask:Cultures` names a language other than English, and
not otherwise**: English is what a runtime without culture data formats in anyway, so the `"en"` a new app
starts with costs nothing, and adding `"hu"` turns ICU on with no other edit.

To decide yourself — a language added only in code, with `UseCulture` — set the property:

```xml
<RaskGlobalization>true</RaskGlobalization>
```

`false` under a non-English list is obeyed, with a build warning, since every language would then format as
English.

Measured on the WASM showcase, publishing the same trimmed app with and without it:

| | raw | brotli (what a host serves) |
| --- | --- | --- |
| without ICU | 12.44 MB | 3.28 MB |
| with ICU | 16.36 MB | 4.33 MB |
| **cost** | **+3.92 MB** | **+1.05 MB (+32%)** |

Re-measured for [#853](https://github.com/pal-tamas/rask/issues/853) and still right: +3.90 MB raw /
+1.06 MB brotli (+33%) on the current tree. The figures were always the cost of the **shards** — see
below — which is what has shipped all along.

Roughly a third of that is the `icudt*.dat` files themselves; the rest is a larger `dotnet.native.wasm`
and `System.Private.CoreLib`, because turning globalization on brings back runtime code that invariant
mode trims away. That is why it follows the list rather than being on for every browser app; on `server`
the runtime already carries ICU and it costs nothing.

Without it every culture formats dates and numbers identically, and the app says so once at startup
rather than once per render.

**Translated text works either way** — lookup is keyed on a language tag rather than a `CultureInfo`,
so an app can ship three languages with no ICU at all. A runtime without culture data can still *name*
a culture (the build turns `PredefinedCulturesOnly` off for that), and negotiation matches tags as
strings, so `hu-HU` still finds your `hu`. Only date/number *formatting* falls back to the invariant
culture's — except English's.

**English needs no ICU (#1305).** An English-only app (no `Rask:Cultures`, or English alone) ships no ICU, the
smallest bundle there is, and still formats as US English: `en` and `en-US` are written with US English's currency
sign, number, percent and date/time patterns, which Rask carries built in — a handful of values, where ICU is a
megabyte. `{price:C}` is `$1,234.50`, a date `3/14/2026`, a month `March 2026`, exactly as on the server. Any other
English (`en-GB`) or language without ICU formats as the invariant culture; list it in `Rask:Cultures` and ICU ships.

**The prerender bakes with the culture data the bundle ships.** An app built with `InvariantGlobalization` is
prerendered without culture data too, so the baked page is the one the browser then renders — US English for
English, the invariant culture's formatting for anything else. Turn ICU on (`Rask:Cultures` with another language,
or `RaskGlobalization`) and both bake and browser format with real culture data.

One property covers all three halves of this, because each default is a trap on its own:

- `PredefinedCulturesOnly` would otherwise default to `true` under invariant globalization, and
  `CultureInfo.GetCultureInfo("hu-HU")` **throws** rather than falling back — so the build turns it off
  whether ICU ships or not (a culture without data still has a name, which is all its text needs)
- the runtime otherwise has **no culture data at all**, so every named culture formats as the invariant one

### What ships, and the one thing to know about it

A globalized WASM publish carries **three reduced ICU shards**, not one full `icudt.dat`:

```
icudt_EFIGS.<hash>.dat    English, French, Italian, German, Spanish
icudt_CJK.<hash>.dat      Chinese, Japanese, Korean
icudt_no_CJK.<hash>.dat   everything else — including Hungarian, and English
```

The runtime loads **one of them**, chosen at boot, and it chooses from the *visitor's browser*
(`navigator.languages[0]`) rather than from the languages your app ships. So a second language works
for a visitor whose browser is already set to it, and an `en`+`hu` app opened in an **English** browser
loads EFIGS — which has no Hungarian. With `PredefinedCulturesOnly=false`, `hu-HU` then resolves, does
not throw, and formats dates in English.

> **Known limitation**, tracked in [#853](https://github.com/pal-tamas/rask/issues/853). Rask set
> `WasmIncludeFullIcu` intending to ship full ICU and avoid this; the SDK's property is
> `WasmIncludeFullIcuData`, so it was never read. Correcting the spelling turns out **not** to help
> either: that property is honoured only by the `WasmAppBuilder` bundle path, and a Rask app publishes
> through `Microsoft.NET.Sdk.WebAssembly`, whose pipeline has no ICU handling of its own. Measured —
> publishing with the property `true` and `false` produces byte-identical output.
>
> If your app ships more than one language and its speakers may arrive with a different browser
> language, be aware of this. A single-language app is unaffected.

## Translating the framework's own text

Rask draws a little text of its own — the pager's "Showing 1 to 10 of 13 results", a select's "No results
found", a date picker's "Select a date", the names a screen reader hears for a close button. Every one of
them is a `RaskString` key with its English beside it in the code, and is looked up in this order:

1. **your app's** `Resources/RaskStrings.{culture}.json`, if it has the key
2. **the UI kit's own** translation — `Rask.Ui` ships **Hungarian** (`hu`) beside its English
3. the English

So an app that lists `hu` in `SupportedCultures` gets a Hungarian pager, select, date picker and editor toolbar
with no catalog of its own, and a language switch repaints them like any other text. The kit's
translations apply only to the languages your app says it ships — an app with no `SupportedCultures` keeps
the English whatever the server's or the browser's language is. Month and weekday names, dates and numbers
are not in any catalog: they come from the culture. So does the word a `Ui.DatetimePicker` writes between its
date and its time — " at ", " à ", " um ", or none in Japanese — from Unicode CLDR in the picker's `.Locale(…)`.

### Adding a language, or changing a word

The reserved catalog is an ordinary JSON file whose keys are `RaskString` members. Write the keys you want
and leave the rest: anything you have not translated falls through to the kit's own translation, then to
the English.

```jsonc
// Resources/RaskStrings.hu.json — the kit already speaks Hungarian. This overrides two of its words.
{
  "ConfirmLeaveStay": "Nem",
  "ConfirmLeaveLeave": "Igen"
}
```

```jsonc
// Resources/RaskStrings.de.json — a language the kit does not ship: the pager and the form controls.
{
  "PaginationSummary": "{0}–{1} von {2} Ergebnissen",
  "PaginationPrevious": "« Zurück",
  "PaginationNext": "Weiter »",

  "SelectEmpty": "Keine Ergebnisse",
  "SelectLoading": "Wird geladen…",
  "SelectSearchPlaceholder": "Suchen…",
  "SelectSearchClear": "Suche leeren",
  "SelectClear": "Auswahl aufheben",
  "SelectSelectedSuffix": "ausgewählt",

  "DatePickerPlaceholder": "Datum wählen",
  "DatePickerRangePlaceholder": "Zeitraum wählen",
  "DatePickerConfirm": "Übernehmen",
  "DatePickerCancel": "Abbrechen",
  "CalendarToday": "Heute",
  "PickerPreviousMonth": "Vorheriger Monat",
  "PickerNextMonth": "Nächster Monat",

  "TimePickerPlaceholder": "Uhrzeit wählen",
  "PickerClear": "Löschen",

  "InputClear": "Eingabe löschen",
  "InputCopy": "In die Zwischenablage kopieren",
  "InputTogglePassword": "Passwort ein- oder ausblenden",
  "InputChooseFile": "Datei auswählen",
  "InputChooseFiles": "Dateien auswählen",
  "InputNoFile": "Keine Datei ausgewählt",

  "ModalClose": "Dialog schließen"
}
```

No neutral file: the framework's English lives in its own code. A misspelled key is a build error (RASK051)
listing the valid names.

**A text that carries values numbers them** — `{0}`, `{1}`, `{2}` — so a translation puts them in its own
order, and may give one a .NET format: the Hungarian pager is `"{2} találatból {0}–{1}."`, and
`"{2:N0}"` would group the total's thousands. The values are written in the visitor's culture. Asking for a
value the text does not carry (`{3}` in the pager's summary), or naming one (`{total}`), is a build error
too. There are no plural forms here: none of these texts changes with its number in English, and a count
stands before a singular in Hungarian.

The kit's own Hungarian is the same kind of file, `src/Rask.Ui/Resources/RaskStrings.hu.json`, compiled by
the same generator. A component library of your own ships translations for the framework texts it draws the
same way — the file, and `<RaskStringsLibrary>true</RaskStringsLibrary>` in its project, which registers
them a layer under the app's catalog instead of in its place.

### A value object's messages

A value object declared from a base record words what its rules refuse from this catalog, in the Server and the
WebAssembly host alike — in a form, in a JSON body, in a save:

```csharp
public sealed partial record SupplierName(string Value) : Text(Value, MaxLength: 100);
public sealed partial record SupplierEmail(string Value) : Email(Value);
public sealed partial record PaymentDays(int Value) : Integer(Value, Min: 1, Max: 30);
// hu: "Kötelező kitölteni."  "Maximum 100 karakter hosszúnak kell lennie."
//     "Érvényes e-mail-címet adjon meg."
```

- **Every base's rule** has a key — the `Validation…` rows of [the table below](#every-key). The declared numbers are
  the text's values, written in the reader's culture.
- **Your own words win.** A value object's `Message:` argument, and a `Problem` of its own `Rules()`, say exactly what
  they say.
- **A save's own refusals** use the same keys: a bare text column past its `HasMaxLength` says `ValidationTooLong`, a
  NOT NULL one left `null` `ValidationRequired`, a decimal past its `HasPrecision` `ValidationDigits`.

Rask reads no DataAnnotations attribute message and no .NET validation resource (`AddValidation(o =>
o.LocalizerProvider = …)` and its `RequiredAttribute_Error` keys): validation attributes are
[RASK369](diagnostics.md#rask369).

### Every key

What each key says in English, and where it is drawn. A component's own props still win where it has them —
`Ui.Select.Empty("…")`, `Ui.DatePicker.Placeholder("…")`, `Ui.ConfirmLeave.Stay("…")`: the catalog is what
they say when you set nothing.

| Key | Where | English |
|---|---|---|
| `PickerPreviousMonth` | Calendar | `Previous month` |
| `PickerNextMonth` | Calendar | `Next month` |
| `PickerHour` | Time picker | `Hour` |
| `PickerMinute` | Time picker | `Minute` |
| `PickerSecond` | — (nothing reads it today) | `Second` |
| `PickerClear` | Time picker | `Clear` |
| `NotFoundTitle` | Not-found page | `Page not found` |
| `NotFoundBody` | Not-found page | `No route is registered for {0}.` |
| `NotFoundBackHome` | Not-found page | `Back to home` |
| `ErrorHeading` | Error page | `Something went wrong` |
| `ErrorTryAgain` | Error page | `Try again` |
| `ErrorReload` | Error page | `Reload this page` |
| `PaginationSummary` | Pagination | `Showing {0} to {1} of {2} results` |
| `PaginationPrevious` | Pagination | `« Previous` |
| `PaginationNext` | Pagination | `Next »` |
| `TableEmpty` | Table drawn from a query | `No results.` |
| `CalendarToday` | Calendar | `Today` |
| `DatePickerPlaceholder` | Date picker | `Select a date` |
| `DatePickerRangePlaceholder` | Date picker | `Select a date range` |
| `DatePickerConfirm` | Date picker | `Select date` |
| `DatePickerCancel` | Date picker | `Cancel` |
| `DatePickerMonth` | Date picker | `Month` |
| `DatePickerDay` | Date picker | `Day` |
| `DatePickerYear` | Date picker | `Year` |
| `DatePickerMonthPlaceholder` | Date picker | `mm` |
| `DatePickerDayPlaceholder` | Date picker | `dd` |
| `DatePickerYearPlaceholder` | Date picker | `yyyy` |
| `DateRangePresetToday` | Date picker | `Today` |
| `DateRangePresetYesterday` | Date picker | `Yesterday` |
| `DateRangePresetThisWeek` | Date picker | `This Week` |
| `DateRangePresetLastWeek` | Date picker | `Last Week` |
| `DateRangePresetLast7Days` | Date picker | `Last 7 Days` |
| `DateRangePresetThisMonth` | Date picker | `This Month` |
| `DateRangePresetLastMonth` | Date picker | `Last Month` |
| `DateRangePresetThisQuarter` | Date picker | `This Quarter` |
| `DateRangePresetLastQuarter` | Date picker | `Last Quarter` |
| `DateRangePresetThisYear` | Date picker | `This Year` |
| `DateRangePresetLastYear` | Date picker | `Last Year` |
| `DateRangePresetLast14Days` | Date picker | `Last 14 Days` |
| `DateRangePresetLast30Days` | Date picker | `Last 30 Days` |
| `DateRangePresetLast3Months` | Date picker | `Last 3 Months` |
| `DateRangePresetLast6Months` | Date picker | `Last 6 Months` |
| `DateRangePresetYearToDate` | Date picker | `Year to Date` |
| `DateRangePresetTomorrow` | Date picker | `Tomorrow` |
| `DateRangePresetNextWeek` | Date picker | `Next Week` |
| `DateRangePresetNext7Days` | Date picker | `Next 7 Days` |
| `DateRangePresetNextMonth` | Date picker | `Next Month` |
| `DateRangePresetNextQuarter` | Date picker | `Next Quarter` |
| `DateRangePresetNextYear` | Date picker | `Next Year` |
| `DateRangePresetNext14Days` | Date picker | `Next 14 Days` |
| `DateRangePresetNext30Days` | Date picker | `Next 30 Days` |
| `DateRangePresetNext3Months` | Date picker | `Next 3 Months` |
| `DateRangePresetNext6Months` | Date picker | `Next 6 Months` |
| `DateRangePresetAllTime` | Date picker | `All Time` |
| `DateRangePresetCustom` | Date picker | `Custom` |
| `SelectLoading` | Select | `Loading...` |
| `SelectEmpty` | Select | `No results found` |
| `SelectSearchPlaceholder` | Select | `Search...` |
| `SelectSearchClear` | Select | `Clear command input` |
| `SelectClear` | Select | `Clear selected` |
| `SelectSelectedSuffix` | Select | `selected` |
| `TimePickerPlaceholder` | Time picker | `Select a time` |
| `TimePickerMeridiem` | Time picker | `AM/PM` |
| `TimePickerHourPlaceholder` | Time picker | `hh` |
| `TimePickerMinutePlaceholder` | Time picker | `mm` |
| `DatetimePickerPlaceholder` | Datetime picker | `Select a date and time` |
| `DatetimePickerRangePlaceholder` | Datetime picker | `Select a date and time range` |
| `DatetimePickerClear` | Datetime picker | `Clear date and time` |
| `DatetimePickerTime` | Datetime picker | `Time` |
| `DatetimePickerStart` | Datetime picker | `Start` |
| `DatetimePickerEnd` | Datetime picker | `End` |
| `DatetimePickerEndBeforeStart` | Datetime picker | `End must be after start` |
| `DatetimePickerSelect` | Datetime picker | `Select` |
| `EditorLabel` | Editor | `Rich text editor` |
| `EditorToolbar` | Editor | `Formatting` |
| `EditorBold` | Editor | `Bold` |
| `EditorItalic` | Editor | `Italic` |
| `EditorStrike` | Editor | `Strikethrough` |
| `EditorUnderline` | Editor | `Underline` |
| `EditorBullet` | Editor | `Bullet list` |
| `EditorOrdered` | Editor | `Ordered list` |
| `EditorBlockquote` | Editor | `Blockquote` |
| `EditorCode` | Editor | `Code` |
| `EditorHighlight` | Editor | `Highlight` |
| `EditorSubscript` | Editor | `Subscript` |
| `EditorSuperscript` | Editor | `Superscript` |
| `EditorUndo` | Editor | `Undo` |
| `EditorRedo` | Editor | `Redo` |
| `EditorLink` | Editor | `Insert link` |
| `EditorUnlink` | Editor | `Unlink` |
| `EditorAlign` | Editor | `Align` |
| `EditorAlignLeft` | Editor | `Left` |
| `EditorAlignCenter` | Editor | `Center` |
| `EditorAlignRight` | Editor | `Right` |
| `EditorHeading` | Editor | `Styles` |
| `EditorHeadingText` | Editor | `Text` |
| `EditorHeading1` | Editor | `Heading 1` |
| `EditorHeading2` | Editor | `Heading 2` |
| `EditorHeading3` | Editor | `Heading 3` |
| `InputClear` | Input | `Clear input` |
| `InputCopy` | Input | `Copy to clipboard` |
| `InputTogglePassword` | Input | `Toggle password visibility` |
| `InputChooseFile` | Input | `Choose file` |
| `InputChooseFiles` | Input | `Choose files` |
| `InputNoFile` | Input | `No file chosen` |
| `ModalClose` | Modal | `Close modal` |
| `ConfirmLeaveStay` | Confirm leave | `Stay` |
| `ConfirmLeaveLeave` | Confirm leave | `Leave` |
| `ConfirmLeaveQuestion` | A form's `.ConfirmLeave()` with no question of its own | `Leave without saving?` |
| `ConfirmLeaveHeading` | A title for the layout's `Ui.ConfirmLeave`, where the layout gives it one (`.Heading(RaskStrings.Get(RaskString.ConfirmLeaveHeading, "Unsaved changes"))`) | `Unsaved changes` |
| `FormButtonsCancel` | Form buttons | `Cancel` |
| `FormButtonsSave` | Form buttons | `Save` |
| `FormButtonsRemove` | Form buttons (the button, and the title of its question) | `Delete` |
| `RowActionsEdit` | Row actions (the menu's edit item) | `Edit` |
| `RowActionsRemove` | Row actions (the menu's delete item, and the title of its question) | `Delete` |
| `RowActionsHeading` | A table's row actions column with no words of its own, for a screen reader; the ⋯'s tooltip | `Actions` |
| `RowActionsView` | Row actions (the menu's item that opens the row to be looked at) | `View` |
| `RowActionsArchive` | Row actions (the archive item of an archivable row, and the title of its question) | `Archive` |
| `RowActionsRestore` | Row actions (the restore item, and the title of its question) | `Restore` |
| `ArchiveQuestion` | Row actions: what the archive item asks first | `Archive it? It is kept, read only, and can be restored.` |
| `RestoreQuestion` | Row actions: what the restore item asks first | `Restore it?` |
| `FilterArchived` | `Ui.Switch.ShowsArchived(…)`, a list's archived filter | `Archived` |
| `ArchivedReadOnly` | What a write to an archived record (or in an archived tenant) says | `Archived — read only.` |
| `TenantArchived` | What signing in to an archived tenant's account says | `The account is archived.` |
| `TenantArchivedBanner` | `Ui.Main`'s banner over an archived tenant an administrator entered | `Archived account — read only` |
| `RemoveQuestion` | Form buttons and row actions: a delete given no question of its own | `Are you sure you want to delete it?` |
| `SelectChoose` | Select and pillbox given rows by `.Choices(…)`, while nothing is chosen | `Choose...` |
| `SelectAll` | Select and pillbox given `.NoneMeansAll()`, while nothing is chosen | `All` |
| `ValidationFileEmpty` | Validation — an empty file (`FileValue`) | `The file is empty.` |
| `ValidationFileTooLarge` | Validation — a file larger than a value object's `FileValue(MaxSize: …)`; `{0}` is the size (`10 MB`) | `The file may be at most {0}.` |
| `ValidationFileContent` | Validation — a file whose bytes are not of the type its name says (`FileValue`); `{0}` is the extension | `The file's content is not a {0} file.` |
| `FormTabsInvalid` | Form tabs: what a tab's red count says to a screen reader | `Fields to correct: {0}` |
| `ChartLine` | Chart (a screen reader's name for a chart of lines) | `Line chart` |
| `ChartArea` | Chart (… of areas) | `Area chart` |
| `ChartBar` | Chart (… of bars) | `Bar chart` |
| `ChartScatter` | Chart (… of points alone) | `Scatter chart` |
| `ChartPie` | Chart (… pie) | `Pie chart` |
| `ChartDonut` | Chart (… donut) | `Donut chart` |
| `Chart` | Chart (… of mixed kinds) | `Chart` |
| `ChartNoData` | Chart (a chart with no rows) | `No data.` |
| `ChartDataPoints` | Chart (how many rows, the first and last) | `{0} data points, {1} to {2}.` |
| `ChartDataPoint` | Chart (a chart of one row) | `1 data point, {0}.` |
| `ChartSlices` | Chart (how many slices, the first and last) | `{0} slices, {1} to {2}.` |
| `ChartSlice` | Chart (a pie of one slice) | `1 slice, {0}.` |
| `ChartValueRange` | Chart (the least and the most value) | `Values from {0} to {1}.` |
| `ChartColumnValue` | Chart (the rows' table: a series nothing names) | `Value` |
| `ChartColumnSeries` | Chart (the rows' table: an unnamed series beside others) | `Series {0}` |
| `ChartColumnRow` | Chart (the rows' table: rows nothing names) | `Row` |
| `ChartColumnDate` | Chart (the rows' table: rows named by a date) | `Date` |
| `ChartColumnLabel` | Chart (the rows' table: rows named by a label) | `Label` |
| `OtpCharacter` | OTP input | `Character {0} of {1}` |
| `SliderRangeStart` | Slider | `{0} start range` |
| `SliderRangeEnd` | Slider | `{0} end range` |
| `SidebarToggle` | Sidebar | `Toggle sidebar` |
| `SidebarSearch` | Sidebar | `Search` |
| `CommandEmpty` | Command | `No results found` |
| `FileItemRemove` | File upload | `Remove file` |
| `FileTooLarge` | File field: a picked file larger than its `MaxSize` (`Ui.Field.Bind` over an `Upload`) | `The file is too large.` |
| `ValidationRequired` | Validation | `This field is required.` |
| `ValidationWholeNumber` | Validation | `Enter a whole number.` |
| `ValidationNumber` | Validation | `Enter a number.` |
| `ValidationNumberRange` | Validation | `The number is out of range.` |
| `ValidationDate` | Validation | `Enter a valid date.` |
| `ValidationTime` | Validation | `Enter a valid time.` |
| `ValidationNotFound` | Validation — a form's list of ids or rows (Rask.Data) | `Something chosen here does not exist.` |
| `ValidationNoSuch` | Validation — a reference, or an id an operation is handed, that names no row; `{0}` the referencing member's `[Display(Name)]`, else the aggregate's type name in words (Rask.Data) | `No such {0}.` |
| `ValidationDuplicateRow` | Validation — a form's list of rows | `The same row is in this list twice.` |
| `MoneyCurrencyUnknown` | Money — a currency code ISO 4217 does not have (`Currency.Of`, `InvalidCurrency`); `{0}` the code | `"{0}" is no ISO 4217 currency code.` |
| `MoneyCountryUnknown` | Money — a country code ISO 3166-1 does not have (`Country.Of`, `InvalidCountry`); `{0}` the code | `"{0}" is no ISO 3166-1 country code.` |
| `CultureUnknown` | A tag Unicode CLDR has no culture of (`Culture.Of`, `InvalidCulture`); `{0}` the tag as given | `"{0}" is no culture Unicode CLDR has data for.` |
| `MoneyPricingRate` | Money — a net and a gross the VAT rate does not join within one minor unit (`Pricing.FromBoth`, `InvalidPricing`); `{0}` the net, `{1}` the gross, `{2}` the rate | `The net {0} and the gross {1} do not agree at {2}% VAT.` |
| `MoneyPricingNet` | Money — a net above the gross or of the other sign (`Pricing.FromBoth`, `InvalidPricing`); `{0}` the net, `{1}` the gross | `The net {0} does not fit the gross {1}.` |
| `MoneyCurrencyMismatch` | Money — two currencies counted together (`CurrencyMismatch`); `{0}` and `{1}` the codes | `{0} and {1} cannot be counted together.` |
| `AccountNameTaken` | Accounts — a sign-in name another account holds, under `Name` (`User.Create` / `User.Update` of an `IUser`) | `Another account already signs in with this name.` |
| `AccountEmailTaken` | Accounts — an address another account holds, under `Name` (`User.Create` / `User.Update`) | `Another account already signs in with this email address.` |
| `AccountEmailInvalid` | Accounts — a sign-in that is no email address, under `Name` | `Enter a valid email address.` |
| `AccountNameLength` | Accounts — a blank or too long `[SignInName]`; `{0}` the longest | `A name is 1 to {0} characters.` |
| `AccountPasswordTooShort` | Accounts — a password under `MinimumPasswordLength`, under `Password`; `{0}` the fewest characters | `Passwords must be at least {0} characters.` |
| `AccountPasswordTooLong` | Accounts — a password longer than bcrypt takes, under `Password`; `{0}` the most bytes | `Passwords must be at most {0} bytes.` |
| `ValidationDateMin` | Validation — a date typed into a picker before its `Min` | `Choose a date on or after {0}.` |
| `ValidationDateMax` | Validation — a date typed into a picker after its `Max` | `Choose a date on or before {0}.` |
| `ValidationUnavailable` | Validation — a date or time typed into a picker that is `Unavailable` | `{0} is not available.` |
| `ValidationRangeMin` | Validation — a range shorter than its picker's `MinRange` | `Choose a range of at least {0} days.` |
| `ValidationRangeMax` | Validation — a range longer than its picker's `MaxRange` | `Choose a range of at most {0} days.` |
| `ValidationTimeMin` | Validation — a time typed before its picker's earliest | `Choose a time at or after {0}.` |
| `ValidationTimeMax` | Validation — a time typed after its picker's latest | `Choose a time at or before {0}.` |
| `ValidationTooLong` | Validation — `Rules.TooLong`, a value object's `MaxLength`, a save past a text column's `HasMaxLength` | `Enter at most {0} characters.` |
| `ValidationTooShort` | Validation — a value object's `MinLength` | `Enter at least {0} characters.` |
| `TableCellYes` | Table: a `Ui.TableCell.For` over a `bool` that is true | `Yes` |
| `TableCellNo` | Table: a `Ui.TableCell.For` over a `bool` that is false | `No` |
| `ValidationEmail` | Validation — a value object declared from `Email` | `Enter a valid email address.` |
| `ValidationPhone` | Validation — a value object declared from `Phone` | `Enter a valid phone number.` |
| `ValidationWebAddress` | Validation — a value object declared from `Url` | `Enter a valid http or https address.` |
| `ValidationPattern` | Validation — a value object's `Pattern` with no `Message` | `Enter a value in the expected format.` |
| `ValidationFileType` | Validation — an extension a `FileValue(Types: …)` does not name | `Choose a file of type {0}.` |
| `FormSaveFailed` | Form | `The save failed. Please try again.` |
| `FormChangedMeanwhile` | A form over a query (`Form.Model(query)`), when the record was saved meanwhile and the reader changed the copy | `Someone changed this meanwhile.` |
| `FormReload` | Beside `FormChangedMeanwhile`: takes the record as stored now | `Reload` |
| `ValidationTaxNumber` | Validation — a value object declared from `TaxNumber`; `{0}` an example of the region's | `Enter a valid tax number, e.g. {0}.` |
| `ValidationIban` | Validation — a value object declared from `Iban`; `{0}` an example of the region's | `Enter a valid IBAN, e.g. {0}.` |
| `PhoneNationalPrefixAfterCountryCode` | Phone — the national prefix typed after the calling code (`+36 06 30…`); `{0}` the calling code, `{1}` the prefix, `{2}` the number meant | `Leave out the national prefix {1} after +{0}: {2}.` |
| `ValidationCodeUnknown` | Validation — a value a [code](domain.md#a-fixed-set-in-code-code) does not declare (`FuelType.Create(9)`, a save writing one a column held); `{0}` the value as stored | `"{0}" is not one of the values.` |
| `ValidationCodeRetired` | Validation — a save writing a `[Retired]` value of a code to a row that did not hold it; `{0}` the value's name | `{0} is no longer in use.` |
| `ErrorReference` | Error page | `The problem has been recorded. If it keeps happening, quote this reference: {0}` |
| `HandlerFailed` | Toast | `That did not work. Please try again.` |
| `ErrorTitle` | Error page | `Application error` |
| `CarouselRole` | Carousel | `carousel` |
| `CarouselLabel` | Carousel | `Items` |
| `CarouselSlideRole` | Carousel | `slide` |
| `CarouselSlideLabel` | Carousel | `{0} of {1}` |
| `CarouselPrevious` | Carousel | `Previous slide` |
| `CarouselNext` | Carousel | `Next slide` |
| `CarouselIndicators` | Carousel | `Choose slide to display` |
| `CarouselShowSlide` | Carousel | `Show slide {0}` |
| `PhoneChangeCountry` | Phone | `Change country` |
| `ConnectionReconnecting` | Reconnect overlay | `Reconnecting…` |
| `ConnectionOffline` | Reconnect overlay | `You're offline — waiting to reconnect…` |
| `ConnectionStillTrying` | Reconnect overlay | `Still trying to reconnect…` |
| `ConnectionRetry` | Reconnect overlay | `Retry now` |
| `ConnectionReload` | Reconnect overlay | `Reload` |
| `ConnectionUpdating` | Reconnect overlay | `Updating…` |
| `ConnectionAuthenticating` | Reconnect overlay | `Authenticating…` |
| `ConnectionSessionTimedOut` | Reconnect overlay | `Your session timed out. Reload to continue.` |
| `CommandClear` | Command | `Clear command input` |
| `CommandClose` | Command | `Close command modal` |
| `HandlerForbidden` | Toast | `You do not have permission to do that.` |
| `HandlerChangedMeanwhile` | Toast: a press from a page that changed before it arrived — its row, toast or item gone or replaced — ran nothing | `This changed meanwhile.` |
| `PageForbidden` | Page | `You do not have permission to view this page.` |
| `PageNotFound` | Page | `The page you requested could not be found.` |
| `ConfirmHeading` | Confirm | `Confirm` |
| `ConfirmYes` | Confirm | `Yes` |
| `ConfirmNo` | Confirm | `No` |
| `PdfPageNumber` | PDF foot (Rask.Pdf) | `{0} / {1}` |
| `Filters` | Filters | `Filters` |
| `FiltersClear` | Filters | `Clear filters` |
| `FiltersClearAll` | Filters | `Clear all` |
| `FiltersClose` | Filters | `Close` |
| `FilterRemove` | Filters | `Remove filter {0}` |
| `FiltersSelectedCount` | Filters: a badge of two or more names, `Ui.Filter.Shown(names)` | `{0} selected` |
| `FilterRangeFrom` | Filters: a range's first field, `Ui.Filter.Range` | `From` |
| `FilterRangeTo` | Filters: a range's second field | `To` |
| `FilterRangeAtLeast` | Filters: a range's badge, its least alone | `at least {0}` |
| `FilterRangeAtMost` | Filters: a range's badge, its most alone | `at most {0}` |
| `FilterRangeBetween` | Filters: a range's badge, both ends | `{0} – {1}` |
| `ToastClose` | Toast: its close control (a cross) | `Close notification` |
| `FieldRequired` | Field: the badge beside the label of a field that must be filled | `Required` |
| `ValidationNumberMin` | Validation — a number below a value object's `Number(Min: …)` / `Integer(Min: …)` | `Enter {0} or more.` |
| `ValidationNumberMax` | Validation — a number above a value object's `Number(Max: …)` / `Integer(Max: …)` | `Enter {0} or less.` |
| `ValidationDecimals` | Validation — more decimal places than a value object's `Number(Scale: …)` | `Enter at most {0} decimal places.` |
| `ValidationDigits` | Validation — a save of a number with more digits before the point than its column's `HasPrecision(p, s)` leaves; `{0}` the precision, `{1}` the scale | `Enter at most {0} digits, at most {1} of them after the decimal point.` |
| `ValidationRangeNotBefore` | Validation — a range's end before its start (`Range(Start, End)`) | `It cannot be before the start, {0}.` |
| `ValidationRangeAfter` | Validation — a strict range's end not after its start (`Range(Start, End, Strict: true)`) | `It must be after the start, {0}.` |
| `ValidationTaken` | Validation — an index of EF Core's own plain `HasIndex(…).IsUnique()`, which says no sentence of its own (Rask.Data) | `This is already taken.` |
| `ValidationInUse` | Validation — a delete refused by a table the model does not map (Rask.Data) | `This is still in use, so it cannot be deleted. Delete or change what refers to it first.` |
| `ValidationNameTaken` | Validation — a unique value property called `Name`; `{0}` the type's `[DisplayName]`, lowered (Rask.Data) | `A {0} with this name already exists.` |
| `ValidationValueTaken` | Validation — a unique value property other than `Name`; `{0}` the member's `[Display(Name)]`, `{1}` the type's, lowered (Rask.Data) | `A {1} with this {0} already exists.` |
| `ValidationTakenByAnother` | Validation — a unique `BelongsTo`; `{0}` the referenced row's name, `{1}` the aggregate holding the reference (Rask.Data) | `The {0} already belongs to another {1}.` |
| `ValidationInUseBy` | Validation — a delete the database refuses with no sentence written; `{0}` the deleted type's name, `{1}` the referring row's aggregate's (Rask.Data) | `The {0} cannot be deleted: a {1} refers to it. Delete or change that {1} first.` |
| `NoSuchKey` | Not found — what the log says of a key no row has (`Find(id)`'s `NotFound`, its `Message`; Hungarian included), `{0}` the aggregate's name, `{1}` the key; a reader is told `ValidationNoSuch`, with no key (Rask.Data) | `No such {0}: {1}.` |
| `ValidationChangedSince` | Validation — a save over an aggregate somebody else saved since it was read, about the whole form (`Find(id, version)`, `Update`, `Save()`; Rask.Data) | `Someone else changed this in the meantime. Reload it and try again.` |
| `ChangedMeanwhileReread` | Validation — a write from a page over an aggregate somebody saved since the page showed it; the page has read it again ([the page checks what it showed](data.md#the-page-checks-what-it-showed); Rask.Data) | `Someone changed this meanwhile. We reloaded it — review it and try again.` |
| `DeletedAlready` | Validation — a delete from a page whose record somebody deleted already; the page has read it again ([the page checks what it showed](data.md#the-page-checks-what-it-showed); Rask.Data) | `Someone deleted this in the meantime.` |
| `DeletedMeanwhile` | Validation — a change from a page whose record somebody deleted meanwhile; the page has read it again (Rask.Data) | `Someone deleted this meanwhile.` |
| `ValidationDeletedSince` | Validation — a write over a row somebody else deleted since it was read, about the whole form (a versioned entry, an editor's Delete; Rask.Data) | `Someone else deleted this in the meantime.` |
| `EditorNew` | Editor: the heading of an aggregate's editor over a record not yet saved (`Driver.Editor(…)`), `{0}` the aggregate's name, lowered | `New {0}` |
| `EditorEdit` | Editor: the heading of an aggregate's editor over a stored record (`Driver.Editor(…)`), `{0}` the aggregate's name, lowered | `Edit {0}` |
| `EditorNotFound` | Editor, form: what an aggregate's editor (`Driver.Editor(…)`) and `Ui.Form` over a query show for a record that is gone | `It is not there any more.` |
| `EditorDelete` | Editor: the label of an aggregate's editor's delete button (`Driver.Editor(…)`) | `Delete` |
| `EditorDeleteQuestion` | Editor: what an aggregate's editor asks before it deletes its record (`Driver.Editor(…)`) | `Delete it? This cannot be undone.` |
| `EditorDeleteHeading` | Editor: the heading of the question an aggregate's editor asks before it deletes its record, `{0}` the aggregate's name, lowered | `Delete {0}` |
| `ValidationOverlaps` | Validation — a range saying `Exclusive` that overlaps another row's (Rask.Data), when the row it met cannot be named (two saves at once, an `ExecuteUpdate`); shown under the range's field | `This period overlaps another one.` |
| `ValidationOverlapsWith` | Validation — the same, naming the row it overlaps (asked by a dry run, or looked up once the database refused the save): `{0}` the row's title (`[Title]`, else its `Name`, else its type's name — a child's root's), `{1}` its period | `This period overlaps {0}, {1}.` |
| `RangeOpenEnded` | Format — a range with no end (`Format.Value`), `{0}` its start | `{0} – open-ended` |
| `EditorSaved` | Editor: the toast once an aggregate's editor saved its record and the app handed no `saved:`, `{0}` the aggregate's name, lowered | `{0} saved.` |
| `EditorDeleted` | Editor: the toast once an aggregate's editor deleted its record and the app handed no `deleted:`, `{0}` the aggregate's name, lowered | `{0} deleted.` |
| `ChangeClear` | Change: the Clear beside a field whose value may be taken away rather than kept (`Change<T>`, `Ui.Field.Bind`) | `Clear` |
| `ClearedOnSave` | The note under a field whose stored value its × was clicked to take away (`Secret`, `Attachment`, `Change<T?>`) | `Cleared on save` |
| `ClearUndo` | Beside `ClearedOnSave`: puts the stored value back | `Undo` |
| `ColorPickerOpen` | Color picker | `Open color picker` |
| `ColorPickerOpenWith` | Color picker | `Open color picker, {0}` |
| `ColorPickerInput` | Color picker | `Color` |
| `ColorPickerPlaceholder` | Color picker | `Enter a color` |
| `ColorPickerArea` | Color picker | `Saturation and brightness` |
| `ColorPickerAreaRole` | Color picker | `2D color picker` |
| `ColorPickerAreaValue` | Color picker | `Saturation {0}%, brightness {1}%` |
| `ColorPickerHue` | Color picker | `Hue` |
| `ColorPickerOpacity` | Color picker | `Opacity` |
| `ColorPickerValue` | Color picker | `Color value` |
| `ColorPickerSwatches` | Color picker | `Color swatches` |
| `ColorPickerSelected` | Color picker | `{0} selected` |
| `ColorPickerDropper` | Color picker | `Pick a color from the screen` |
| `ColorPickerClear` | Color picker | `Clear color` |
| `ColorPickerCancel` | Color picker | `Cancel` |
| `ColorPickerSelect` | Color picker | `Select` |
| `ValidationColor` | Validation | `Enter a valid color.` |
| `ColorSwatchRed` | Color picker | `Red` |
| `ColorSwatchOrange` | Color picker | `Orange` |
| `ColorSwatchAmber` | Color picker | `Amber` |
| `ColorSwatchYellow` | Color picker | `Yellow` |
| `ColorSwatchGreen` | Color picker | `Green` |
| `ColorSwatchTeal` | Color picker | `Teal` |
| `ColorSwatchSky` | Color picker | `Sky` |
| `ColorSwatchIndigo` | Color picker | `Indigo` |
| `ColorSwatchPurple` | Color picker | `Purple` |
| `ColorSwatchPink` | Color picker | `Pink` |
| `ColorSwatchRose` | Color picker | `Rose` |
| `ColorSwatchOrangeLight` | Color picker | `Orange light` |
| `ColorSwatchAmberLight` | Color picker | `Amber light` |
| `ColorSwatchLime` | Color picker | `Lime` |
| `ColorSwatchEmerald` | Color picker | `Emerald` |
| `ColorSwatchCyan` | Color picker | `Cyan` |
| `ColorSwatchIndigoLight` | Color picker | `Indigo light` |
| `ColorSwatchVioletLight` | Color picker | `Violet light` |
| `ColorSwatchPinkLight` | Color picker | `Pink light` |
| `ColorSwatchRoseLight` | Color picker | `Rose light` |
| `ColorSwatchStone` | Color picker | `Stone` |
| `ColorSwatchSlate` | Color picker | `Slate` |
| `ColorSwatchBlack` | Color picker | `Black` |
| `ColorSwatchWhite` | Color picker | `White` |
| `DatePickerConfirmRange` | Date picker | `Select range` |
| `DatePickerPresetsPlaceholder` | Date picker | `Choose predefined range...` |

## Docker

The scaffolded image is Debian-based (`mcr.microsoft.com/dotnet/aspnet`) and ships ICU, so nothing to
do. If you switch to an Alpine base, set `InvariantGlobalization=false` and install `icu-libs` — a
container without them formats every culture identically.

## See also

- [Diagnostics](diagnostics.md#rask051) — RASK051 and RASK052 in full
- [Accessibility](accessibility.md) — `lang` on a run of text, versus on the document
