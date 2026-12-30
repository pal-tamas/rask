---
name: flux-component
description: Build or change a Rask.Old component so it looks and behaves EXACTLY like its Flux UI (fluxui.dev) counterpart. Use for every component of the Flux rebuild — a new `Ui.*` component, replacing a kit component that is not Flux's, or fixing a parity difference. Measures Flux's live docs, writes the C# component from the measurements, proves parity with the `flux parity` command (scripts/flux/Flux, C# on Microsoft.Playwright — no Node), converts call sites, and deletes the component it replaces.
---

# flux-component — one Flux UI component, exactly

Rask.Old mirrors Flux UI: Flux's catalogue (51 components, 199 parts), Flux's names, Flux's look and
behaviour **to the pixel and to the keypress**. Its theme is Flux's alone: the zinc scale, the accent and a
`dark` class (the component library the kit started on was removed 2026-10-22).

## The line that is never crossed
`livewire/flux` on GitHub is **proprietary** and its terms forbid derivatives in open source. Rask is
MIT. **Never open, read or copy that repository's Blade, CSS or JS.** Everything comes from the
PUBLIC docs site: its markdown (`https://fluxui.dev/components/<slug>.md`, index at `/llms.txt`) and
its live rendered examples, which `flux measure` measures (`flux <command>` is `dotnet run --project scripts/flux/Flux -- <command>` throughout: the harness, `scripts/flux/Flux/README.md`). Class strings are written from
the measurements, never transcribed from a page's `class` attributes — except the TABLE element, which writes
Flux's literal list read off the live DOM (2026-10-28; an app beats it with `!`). Its headings and cells do NOT
(owner, 2026-11-02, a 9,730-row list was 31.6 MB): their shared look is ONE set of zero-weight rules on
`[data-ui-column]` / `[data-ui-cell]` in `ui.css`, and a cell writes only what differs. A list's OPTION rows the same
(#1316, ~1.3 KB a row was ~0.6 KB after): `[data-ui-option]` / `[data-ui-listbox-option]` and the boxes a select's
row holds, by their place (also in the button's copy, `[data-ui-select-button] [data-value]`), the tick an unclassed
`UiIcon.Unclassed` check; `outline-hidden` after THE KEYBOARD RING, `[data-hidden]` in `rask-ui-corrections`. A row
writes only `group/option` and what differs; `LongSelectBytesTests` holds the exact byte budgets.

## 1. Read and measure
```bash
curl -sS https://fluxui.dev/components/<slug>.md          # examples + the Reference section
dotnet run --project scripts/flux/Flux -- measure artifacts/flux-parity/flux components/<slug>
```
The harness is ONE C# app on Microsoft.Playwright, the version the E2E suites pin (no Node, no npm): its browser
comes from `dotnet run --project scripts/flux/Flux -- install chromium` (or `webkit`), once per Playwright bump;
`-- <command>` with no command lists them all.
`measurements.json` holds, per example and per scheme (light, dark), every node's box and computed
styles, its `::before`/`::after`, and what `:hover`, `:active` and `:focus-visible` change. PNGs of
each example sit beside it — look at them. Flux is Tailwind v4 on the default palette, so a measured
colour IS a Tailwind colour: `oklch(0.274 0.006 286.033)` is `zinc-800`, `rgba(0,0,0,.05) 0 1px 2px` is
`shadow-xs`. Name every value before writing a class. Every detail counts: a bottom border one shade
darker, an inset highlight, 12px on the icon side and 16px on the other.

**A layout page** (`layouts/header`, `layouts/sidebar`) has no examples: it links to full-document demos
(`fluxui.dev/demo/<name>`). `flux parity layouts/<slug>` measures each demo whole — 1280 and 390 wide, light
and dark, as loaded, narrowed to its rail and slid over the page — against one document per demo, written
from a `FluxLayoutParity` (`tests/Rask.Old.Tests/Flux/Parity/SidebarLayoutParity.cs`). What is not rendered
is not compared, and another component placed in the layout is compared as a box.

Behaviour is measured too: open the page, use the component with keyboard and pointer (Playwright via
the harness's `Browsers.Chromium()`, `scripts/flux/Flux/Lib/Browsers.cs`), and write down what each key does before implementing it.
A state no example shows (dragging, uploading, invalid) is read by writing Flux's attribute on the LIVE node
(`el.setAttribute('data-dragging', '')`) and diffing computed styles; when that changes nothing, the state is
decided on the server and cannot be measured — say so in the component, never guess silently.

## 2. Write the component (detail: `reference.md` §2)
- **Nothing beyond Flux** (owner, 2026-10-07): exactly Flux's props, values, attributes and behaviour. The
  only non-Flux surface is the Rask translation of a Livewire / Alpine / PHP mechanism (`Bind`/`Value`,
  a `Callback`, `RouteUrl? Href`, a `Toast`-style facade) plus `Class`. `FluxConformanceTests` is the gate.
- **Look only; behaviour lives in Core** (`AGENTS.md`, `docs/ui-kit.md#principles`): one element stays a
  `UiElement`, several parts compose the Core elements or form; add behaviour Core lacks to Core first.
- Classes come from the measurements, named as Tailwind values; follow `AGENTS.md` and `contributing/api-style.md`,
  XML-doc every public member in a line or two.

## 3. Prove it (detail: `reference.md` §3 and *The harness, as it is*)
1. `tests/Rask.Old.Tests/Flux/Parity/<Name>Parity.cs` derives from `FluxParity` and translates EVERY example
   on Flux's page, in order.
2. Add the part to `Built` in `FluxConformanceTests` (what does not translate goes in `NotTranslated`, with its reason).
3. `flux parity <slug>` until it prints "matches Flux", on both widths (`--view 390x844`); the open-state
   scripts (`flux parity-menu`, `parity-modal`, `parity-select`, …) for whatever opens. Before landing,
   `scripts/flux/parity-all.sh`. Fix the COMPONENT, never the harness, to pass a page.
4. Unit tests in `tests/Rask.Old.Tests/Components/Ui<Name>Tests.cs` — names are sentences, three blocks.

## 4. Replace what it supersedes (detail: `reference.md` §4)
One commit per component: delete what it replaces and its tests, convert every call site (`src/`,
`tests/**`, `docs/**`, `README.md`, `llms.txt`), give it a showcase demo with every Flux example plus its
E2E, `docs/ui-kit.md`, CHANGELOG, the PublicAPI baselines (both TFMs). Then `rask-ship` and `land-on-main`.
