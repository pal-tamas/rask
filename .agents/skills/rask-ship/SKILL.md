---
name: rask-ship
description: The Rask "definition of done". Use before committing or landing any change in the Rask repo — the Mac only edits (no local build, test or format); requires unit tests for new features and E2E tests for site changes, updates the CHANGELOG, reviews for security/perf/memory, proves the change on a ci/<topic> branch run (format, warnings-as-errors build, tests, benchmarks — all in CI), opens a PR from that branch, and lands it on main by fast-forward once the run is green and the PR accepted.
---

# rask-ship — definition-of-done gate

Run this before every commit. Each step is a gate: do not advance with a failing step.
Steps fire based on what changed (step 0 classifies). For the slnx use `Rask.slnx`.

**Principles** (apply throughout): do your best on every change; weigh **user experience, security,
and performance together**, never one at the cost of another; prefer **standard .NET / BCL APIs
over hand-rolled code** (don't reinvent the wheel); **refactor opportunistically** when you touch
code that's duplicated or unclear, holding **SOLID + Clean Code** (`contributing/code-analysis.md#design`); **automate** whatever can be automated; **ask only when truly
blocked** — otherwise pick the sensible default and proceed.

## 0. Classify the change
Look at `git status` / `git diff --stat` and bucket the change:
- **Framework code** — anything under `src/` (esp. `src/Rask.Core/`, `src/Rask.Server/`, `src/Rask.Wasm/`, `src/Rask.Generators/`).
- **The site** — anything under `src/Rask.Site` (the app published to rask.sh).
- **New HTML tag** → also run the `add-html-tag` skill.
- **New diagnostic (RASK0xx)** → also run the `add-diagnostic` skill.
- **User-facing change** (new/changed component, API, prop, behavior visible to app authors) →
  triggers step 3b (the site + README).
- **Docs only** — `docs/`, `*.md` → step 4 (benchmarks) is skipped; still review and a `ci/<topic>` run.

The bucket decides whether steps 3/3b/4 apply.

## The rule: the Mac only edits — CI builds, tests and formats
**Never run `dotnet build`, `dotnet test`, `dotnet format` or a gate script on this machine** (owner,
2026-12-01). You write the code and its tests; the proof is a push to `ci/<topic>`: `ci.yml` runs the
gates the change reaches (`scripts/lib/affected_gates.py`) — format check, warnings-as-errors build with
the analyzers and the public-API gate, unit shards, browser journeys, benchmarks — and FAILS FAST: the first
red job cancels the run. Read the red job (`gh run view <id> --log-failed`), fix, push again.

Before you start: `gh run list --workflow ci --branch main --limit 3`, and the same with
`--workflow full` (the daily run of everything). A red `main` is fixed first.

## 1–2. Format, analyzers, public API — written right, checked by CI
Follow the `.editorconfig` by hand (import order too — only the formatter catches it). Zero warnings:
CA/Meziantou/Roslynator/Sonar/RS0030/IDE/nullable/RASK0xx; FIX a finding, silence one only when
unfixable, at that site, with a `#pragma` reason (contributing/code-analysis.md). Anything public you add, rename
or remove goes into `src/<Project>/PublicAPI/<tfm>/PublicAPI.Unshipped.txt` in the same commit (RS0016/RS0017
quote the exact line) — that diff IS the API review, against `contributing/api-style.md`. Reflection-adjacent code
keeps `src/Rask.Site`'s trimmed publish IL-warning-free (the `site publish` job).

## 3. Tests — unit-first; E2E for site changes
Policy: **unit-test first** for every new feature/bug fix; add E2E **only** when a unit test
can't reach the path (E2E is heavy). **Any `src/Rask.Site` change requires an E2E** journey update.

- Add/adjust unit tests in the sibling `tests/Rask.*.Tests` project (e.g. `tests/Rask.Core.Tests`).
- For `src/Rask.Site` changes, extend the journey in `tests/Rask.Site.E2E.Tests`
  (one comprehensive journey — see `SharedSmokeTests` / `SharedSmokeTests.Journey.cs`).

CI runs them on the `ci/<topic>` push; a red one is re-run alone with
`gh workflow run ci.yml --ref ci/<topic> -f only='<gate name>'`.

## 3b. User-facing changes → sample + docs (keep everything up to date)
If the change is visible to app authors (new/changed component, API, prop, default, behavior):
- **Add or update a demo** in `src/Rask.Site` (and extend the E2E journey in
  `tests/Rask.Site.E2E.Tests` — every `src/Rask.Site` change needs E2E).
- **Update the docs**: the `///` comment of the type (`contributing/documentation.md`), the matching section of `README.md`, and
  `https://rask.sh/docs/guides/diagnostics/` if a RASK0xx changed. Keep the AI guides current too
  (`https://rask.sh/docs/guides/ai-agents/`, root `llms.txt`, and the `AGENTS.md` in the repo root).
- Nothing user-facing ships without a runnable demo on the site + updated docs.
- **Discoverability**: a change to `src/Rask.Site`, `docs/`, `README.md`/`NUGET.md` or a package's
  `Description`/`PackageTags` → run the **`rask-seo`** skill. A new guide needs its `SearchTitle` and
  `Description` (it will not compile without them); a new page needs `PageMeta.For`.

## 4. Benchmarks (framework/render-hotpath changes only)
The `benchmarks` gate (allocation, wire-byte and bundle budgets) runs in CI when the change reaches it;
update a budget in the same commit when the change moves it on purpose, and quote the delta from the job
log in the commit body (the `run-benchmarks` skill).

## 5. CHANGELOG
Add an entry under `## [Unreleased]` in `CHANGELOG.md` (Keep a Changelog format: `### Added/
Changed/Fixed/Security/Performance/...`) in the same commit. **One or two lines**: what changed, and what to write
instead (`**BREAKING**` first when a call site breaks). Reasons and measurements belong in the commit message.

## 6. Review — security / performance / memory
Run the **`rask-review`** skill on the diff and address findings before submitting.

## 7. Land it on `main`
Run the **`land-on-main`** skill: commit, merge `origin/main` in, push `HEAD:refs/heads/ci/<topic>`, open a
PR `ci/<topic>` → `main` (it starts no second run), wait for that `ci` run to be green; once it is accepted the
coordinator pushes that exact sha to `main` (fast-forward, never the merge button) and GitHub marks the PR
merged. External fork PRs are unchanged. Never add a `Co-Authored-By` or `Generated-with` footer —
`.githooks/commit-msg` rejects it.
