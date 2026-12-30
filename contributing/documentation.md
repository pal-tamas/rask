# The documentation is written in the code

A guide on rask.sh is the `///` comment of the type it is about. `scripts/docs/pages.cs` makes the pages from it; the site's
build runs it, and the same text is the IDE's help, the search copy, the page's `.md` twin, `llms.txt` and `llms-full.txt`. One
guide is still a file, `docs/ui-kit.md`.

## A page

The comment of the type a reader starts from, or of a method that is a subject of its own (`Component.OnMount`). In this order: the summary, the examples, the rules, the common mistake.

```csharp
/// <summary>What it is, in two or three sentences. The first is its card, as many as fit 160 characters its search result.</summary>
/// <remarks>
///     <para><b>A heading</b></para>
///     <para>A paragraph. <see cref="HTMLFormElement{TModel}" /> is a link when the type is a page.</para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// Form.Model(_account).OnSubmit(a => Save(a))[ … ]
///     ]]></code>
/// </example>
/// <page address="forms" title="Forms" group="Frontend" order="10" search="Forms in C#: binding, validation and submit" />
```

| Element | On the page |
|---|---|
| `<page>` | `address` under `/docs/guides/`; `group` and `order` in the sidebar (1 is first, and no two pages of a group share a place); `search` is the title of a search result; `description` when the summary's sentences are not 110 to 160 characters |
| `<para><b>…</b></para>` | a heading |
| `<para><b><i>…</i></b></para>` | a heading under one |
| `<code>` | C#, compiled as an app with the page's other examples (`ExamplesInCommentsTests`). Write it in CDATA: `=>` stays readable. Statements may stand alone, beside types; so may markup, and the members of a component |
| `<code lang="bash">` | another language, not compiled |
| `<code source="XDemo.cs">` | the site's demo of that name, running. Say its page's address inside, for the IDE |
| `<list type="table">`, `bullet`, `number` | a table, a list |
| `<see href="https://rask.sh/docs/guides/forms/">` | a link to a page of another package: the whole address, which an IDE opens |
| `<img src="img/x.webp" alt="…">` | a picture of `src/Rask.Site/wwwroot` |
| the summaries of settable properties | the table of steps, unless `<page steps="none">` |
| `<page members="Jobs Enqueuing Db.Lock">` | a table for each of these types, or one member of a type: its public members with their summaries, or the names of an enum. A rule about one member stands there, not in the prose |
| `<settings section="Rask:Cache" page="cache" says="for how long the cache keeps a value" />` on an options class | the page's table of settings: name, default, summary; `says` is its line on the configuration page. The build asks for it on every section Rask reads. `file=".rask/deploy.json"` names another file than `appsettings.json` |
| `<commands />` | the table of the `rask` tool's commands |
| `<diagnostics />` | every descriptor with its two examples (skill `add-diagnostic`) |

The page of a `rask` command stands on its class: its examples, arguments, actions and options are taken from what `--help` prints.

A link to no page or section, an unknown element and a missing picture fail the site's build. An address that goes away needs a
line in `GuideCatalog.Moved` or `Elsewhere` (`GuidesTests` reads every address there ever was from git).

## The text

How Rask is used today: an example, the rule, the common mistake. No history, dates, measurements or internals, no other
framework, no app by name. Whoever changes Rask reads `//` comments and this folder; `///` is for whoever uses it.

## A component of the kit

The pages under `/ui/components/` are made the same way, and nobody writes their comments whole: `scripts/shadcn/generate.cs` puts shadcn's
sentences and sections on the component's class in `src/Rask.Ui/Generated`, with each example named by its class. The summary is one sentence,
which is all an IDE shows at `Ui.Button`; the page stands on the class behind it, and what shadcn says of a part on that part.

| Attribute | On the page |
|---|---|
| `<page parts="Card CardHeader …" shares="UiBlock">` | the reference: each part with what its comment says and its steps, and once what `shares` says of all of them |
| `<code source="CardDemoExample.cs" room="…" window="true">` | an example of `src/Rask.Site.Kit`: drawn live over its code. `room` is how high its box is; one with `window` fills a frame of its own |

What only Rask has to say stands in the half by hand, under a heading (`Usage`, `Invalid`, the part itself under `API Reference`): what stands
under a heading of shadcn's follows shadcn's words there. That half has no summary where the class has a page.

## A lesson

What a reader types into an app over several files (first steps, a tutorial chapter, a deploy) is a folder of
`tests/Rask.Tutorial.Tests`, named as the page's address. Its files are the app's own: they build, and their tests run. What
stands in a `/* … */` of its own lines is the page's text, in Markdown; what is between is shown as code, under the file's path.

```csharp
/*
<page title="Ch 2 · First feature" group="Tutorial" order="3" search="…" files="Product ProductsPage ProductTests" />

You build a products catalog …

## The aggregate
*/

namespace Shop.Features.Products;
```

`files` names the folder's files in the order they are read. Break a file with text only between its types. A lesson with nothing to
type is one file that holds only text. `description` is as on a type's page. A code fence inside the text is shown, not compiled.

A chapter adds files and never changes one of an earlier chapter: a class it adds to is `partial`, and gets a file of its own. The
chapters are also typed into a new app, one after another (`TutorialChapterBuildE2ETests`).
