<!-- Written by scripts/docs/readme.cs from the site's identity, the Introduction and the Counter that compiles (tests/Rask.Ui.Sample/CounterPage.cs). Edit those. -->
<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/rask-logo-dark.svg">
  <img alt="Rask" src="assets/rask-logo.svg" width="300">
</picture>

### Rask is the full-stack .NET web framework: UI, data, auth, background jobs, realtime and deploy in one C# codebase, for a team of one or fifty.

**[Site ↗](https://rask.sh/)** · **[Docs ↗](https://rask.sh/docs/)**

</div>

Components are plain C# classes that return a tree of HTML from `Render()`: state is a field, and an event handler is a delegate.

```csharp
[Route("/counter")]
public sealed partial class Counter : Component
{
    private int _count;

    protected override Component? Render() =>
        Button.OnClick(() => _count++)[$"Current count: {_count}"];
}
```

Every guide shows an example that compiles, the rule and the common mistake. New here? Getting started takes ten minutes, and the tutorial builds a whole shop.

```bash
curl -sSL https://rask.sh/rask.sh | sh
rask new MyApp
cd MyApp && rask dev
```

## The install

Nothing preinstalled: the installer brings the .NET SDK with it, under `$HOME`, with no `sudo`. On Windows it is `irm https://rask.sh/rask.ps1 | iex`. Add `--template wasm` to `rask new` for a standalone browser app. Accounts and cookie sign-in are already on.

## Guides

### Start here

- [Installation](https://rask.sh/docs/installation/)
- [Getting started](https://rask.sh/docs/getting-started/)
- [Building with an AI assistant](https://rask.sh/docs/ai-agents/)

### Tutorial

- [Ch 0 · Overview](https://rask.sh/docs/00-overview/)
- [Ch 1 · Scaffold](https://rask.sh/docs/01-scaffold/)
- [Ch 2 · First feature](https://rask.sh/docs/02-first-feature/)
- [Ch 3 · Orders & auth](https://rask.sh/docs/03-orders-and-auth/)
- [Ch 4 · Background jobs](https://rask.sh/docs/04-background-jobs/)
- [Ch 5 · Email](https://rask.sh/docs/05-email/)
- [Ch 6 · Cache](https://rask.sh/docs/06-cache/)
- [Ch 7 · Events](https://rask.sh/docs/07-outbox-events/)
- [Ch 8 · Production SQLite](https://rask.sh/docs/08-production-sqlite/)
- [Ch 9 · Push](https://rask.sh/docs/09-web-push/)
- [Ch 10 · Watching it run](https://rask.sh/docs/10-ops/)
- [Ch 11 · Deploy](https://rask.sh/docs/11-deploy/)

### Data

- [Aggregates](https://rask.sh/docs/domain/)
- [Value objects](https://rask.sh/docs/value-objects/)
- [Refusals](https://rask.sh/docs/refusals/)
- [Rules of a save](https://rask.sh/docs/rules/)
- [Reading data](https://rask.sh/docs/data/)
- [Queries](https://rask.sh/docs/query/)
- [Parts of an aggregate](https://rask.sh/docs/children/)
- [References](https://rask.sh/docs/references/)
- [References to many](https://rask.sh/docs/many-references/)
- [Transactions and locks](https://rask.sh/docs/transactions/)
- [Many rows at once](https://rask.sh/docs/data-writes/)
- [Commands](https://rask.sh/docs/commands/)
- [Ids](https://rask.sh/docs/ids/)
- [Events](https://rask.sh/docs/outbox/)
- [Archiving](https://rask.sh/docs/archiving/)
- [Tables, indexes and names](https://rask.sh/docs/tables/)
- [Databases and migrations](https://rask.sh/docs/migrations/)
- [Multi-tenancy](https://rask.sh/docs/multi-tenancy/)
- [The current user](https://rask.sh/docs/current/)
- [Time](https://rask.sh/docs/time/)
- [Money](https://rask.sh/docs/money/)
- [Fixed lists](https://rask.sh/docs/codes/)
- [Ranges that may not overlap](https://rask.sh/docs/ranges/)
- [An existing database](https://rask.sh/docs/existing-database/)
- [Full-text search](https://rask.sh/docs/full-text-search/)
- [SQLite in production](https://rask.sh/docs/sqlite/)
- [SQLite without EF Core](https://rask.sh/docs/sqlite-raw/)

### Auth

- [Accounts and signing in](https://rask.sh/docs/authentication/)
- [Who may do what](https://rask.sh/docs/authorization/)
- [Who a live page belongs to](https://rask.sh/docs/live-user/)
- [Signing in elsewhere](https://rask.sh/docs/authentication-providers/)
- [Security of a live app](https://rask.sh/docs/authentication-hardening/)

### Backend services

- [Background jobs](https://rask.sh/docs/jobs/)
- [Jobs somebody waits for](https://rask.sh/docs/job-progress/)
- [Schedules](https://rask.sh/docs/schedules/)
- [Mail](https://rask.sh/docs/mail/)
- [Cache](https://rask.sh/docs/cache/)
- [Files](https://rask.sh/docs/file-storage/)
- [Where files are kept](https://rask.sh/docs/file-providers/)
- [Excel](https://rask.sh/docs/xlsx/)
- [PDF](https://rask.sh/docs/pdf/)
- [Program.cs and HTTP endpoints](https://rask.sh/docs/http-endpoints/)
- [HTTP & files](https://rask.sh/docs/http-and-files/)

### Realtime

- [Push notifications](https://rask.sh/docs/webpush/)

### Frontend

- [Writing components](https://rask.sh/docs/building-components/)
- [Handlers and callbacks](https://rask.sh/docs/callbacks/)
- [Values for everything below](https://rask.sh/docs/context/)
- [Tags](https://rask.sh/docs/elements/)
- [Routing](https://rask.sh/docs/routing/)
- [Moving the reader](https://rask.sh/docs/navigation/)
- [Lifecycle](https://rask.sh/docs/lifecycle/)
- [Live pages](https://rask.sh/docs/render-modes/)
- [What a page answers](https://rask.sh/docs/page-response/)
- [Toasts](https://rask.sh/docs/toasts/)
- [Drag and drop](https://rask.sh/docs/drag-and-drop/)
- [Long lists](https://rask.sh/docs/long-lists/)
- [When something fails](https://rask.sh/docs/errors/)
- [Work beside the page](https://rask.sh/docs/off-thread/)
- [Cached parts of a page](https://rask.sh/docs/cached-fragments/)
- [Styles and scripts of a component](https://rask.sh/docs/js-interop/)
- [Element refs](https://rask.sh/docs/element-refs/)
- [Wrap a JavaScript library](https://rask.sh/docs/js-libraries/)
- [Styles with Tailwind](https://rask.sh/docs/tailwind/)
- [Accessibility](https://rask.sh/docs/accessibility/)
- [Beside an app you have](https://rask.sh/docs/beside-an-app/)
- [WebAssembly app on its host](https://rask.sh/docs/spa/)

### Forms

- [Forms](https://rask.sh/docs/forms/)
- [Binding](https://rask.sh/docs/form-binding/)
- [Form rules](https://rask.sh/docs/form-rules/)
- [Forms over an aggregate](https://rask.sh/docs/requests/)
- [Validation](https://rask.sh/docs/validation/)
- [Building form controls](https://rask.sh/docs/form-controls/)

### Languages

- [Languages](https://rask.sh/docs/localization/)
- [Your own texts](https://rask.sh/docs/translations/)
- [Dates, numbers and order](https://rask.sh/docs/formatting/)
- [An address per language](https://rask.sh/docs/url-per-language/)

### Command line

- [The rask CLI](https://rask.sh/docs/cli/)
- [rask new](https://rask.sh/docs/rask-new/)
- [rask dev](https://rask.sh/docs/rask-dev/)
- [rask db](https://rask.sh/docs/rask-db/)
- [Rehearsing a migration](https://rask.sh/docs/rehearsal/)
- [rask doctor](https://rask.sh/docs/rask-doctor/)
- [rask ci](https://rask.sh/docs/rask-ci/)

### Deploy & operate

- [Deploying to a server](https://rask.sh/docs/deployment/)
- [Secrets](https://rask.sh/docs/secrets/)
- [What survives a deploy](https://rask.sh/docs/surviving-a-deploy/)
- [Configuration](https://rask.sh/docs/configuration/)
- [The log](https://rask.sh/docs/logging/)
- [Observability](https://rask.sh/docs/observability/)
- [The operator dashboard](https://rask.sh/docs/dashboard/)
- [Scaling](https://rask.sh/docs/scaling/)
- [Continuous backup and snapshots](https://rask.sh/docs/sqlite-backups/)
- [Database backups](https://rask.sh/docs/database-backups/)

### Testing

- [Testing](https://rask.sh/docs/testing/)
- [Testing an aggregate](https://rask.sh/docs/testing-data/)
- [Testing a refusal](https://rask.sh/docs/testing-refusals/)
- [Testing in a real browser](https://rask.sh/docs/testing-e2e/)

### Browser & devices

- [An app in the browser](https://rask.sh/docs/wasm/)
- [Pages written at publish](https://rask.sh/docs/prerendering/)
- [Share and gesture triggers](https://rask.sh/docs/sharing/)
- [IndexedDB](https://rask.sh/docs/indexeddb/)
- [Passkeys in the browser](https://rask.sh/docs/webauthn/)
- [Browser APIs](https://rask.sh/docs/browser-apis/)
- [Mobile and PWA](https://rask.sh/docs/pwa/)

### Advanced

- [Strict mode](https://rask.sh/docs/code-analysis/)
- [DevTools](https://rask.sh/docs/devtools/)
- [Diagnostics](https://rask.sh/docs/diagnostics/)
