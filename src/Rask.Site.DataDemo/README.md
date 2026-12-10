# Rask.Site.DataDemo — the full-stack demo on rask.sh

A small browser-WASM app that shows the whole Rask data stack running **inside the browser tab**:

- a `Note : Aggregate<Guid>` (Rask.Data) in a real SQLite database, through EF Core;
- `Form.For(Note.Create)`, a kit form over the note's factory, and a list that refreshes itself because it is a
  component `Query` over `Note`, read again by every save of a note;
- `Form.For(Note.Update, id)` over the newest note's checklist — the generated `Update` takes the
  `HasMany<NoteItem> Items { get; } = []` (kept `InOrder`) as rows, each naming its item by `Id`: a row per item, added and taken away with the kit's buttons, a blank row refused under itself (`Items[1].Text`) as it is left;
- an `Order` with a lifecycle and no `Update` (`OrderLinesForm.cs`): `Ui.Form.Model(Order.ChangeCustomerRequest.Of(id))` holds its lines as `r.Lines`, drawn by hand with `r.Lines.Select(row => Div[…])`; `Order.ChangeCustomer(id, r)` writes them through its verbs `RemoveLine` / `AddLine` / `ChangeLine`, all in one save, a verb's refusal under the row's own control, a removed row struck through until it is undone, and nothing changes once it has shipped;
- `Note.Search(text)` with `FullText.Highlight` / `FullText.Snippet`, rendered by its `MarkedText` component, which wraps each match in `<mark>`;
- `Rask.SQLite.Browser` keeping the database across reloads (IndexedDB snapshots every two seconds).

It is served at **`https://rask.sh/demos/data/`** and embedded as a lazy iframe on the data, full-text-search and
query guides through the site's `data-notes` demo key (`src/Rask.Site/Features/Data/DataNotesDemo.cs`).

## Why a separate app

EF Core, Rask.Data and a native SQLite add about 2.4 MB brotli and ~55 trim warnings to a bundle. In the site that
would be paid by every visitor; here it is paid only by a reader who scrolls a guide to the demo. The site's own
publish stays at zero IL warnings.

## Build, run, publish

```bash
dotnet run --project src/Rask.Site.DataDemo                  # Debug, served at / (the path base is publish-only)
dotnet publish src/Rask.Site.DataDemo -c Release             # what pages.yml does
scripts/run-data-demo-e2e-local.sh                            # publish + Playwright journeys under /demos/data/
```

- **Native linking is required.** Publish without `-p:WasmBuildNative=false` (so the `wasm-tools` workload is
  needed): without it `e_sqlite3` is not linked in and every database call fails at runtime.
- **`<RaskPathBase>/demos/data</RaskPathBase>`** rewrites the published `<base href>`; `.github/workflows/pages.yml`
  copies the publish's `wwwroot` into the site artifact at `demos/data/`.
- **Trimmed, with EF Core's three assemblies rooted** (`TrimmerRootAssembly` in the csproj) and only EF Core's own
  `IL2026`/`IL2104` suppressed. Rask.Data and Rask.SQLite.EntityFrameworkCore are trim-safe
  ([#1132](https://github.com/pal-tamas/rask/issues/1132)), so they need nothing — the recipe in
  [docs/sqlite.md](../../docs/sqlite.md#sqlite-in-the-browser-wasm).

## Wiring

`Program.cs` registers `AddRaskData<NotesDb>()` plus the two context factories. Rask.Data's browser build does the
rest, as a Rask server host does: it points `Db` at `NotesDb` before the first render, and a save of a note reads the
page's `Query(() => Note…)` members again — `App.cs` draws `Form.For(Note.Create)`
and nothing else ([#1137](https://github.com/pal-tamas/rask/issues/1137)).
