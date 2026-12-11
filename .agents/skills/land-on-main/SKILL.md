---
name: land-on-main
description: Land a finished Rask change on main — Conventional-Commit it on the worktree branch, bring main in, push it to a ci/<topic> branch, and push it to main once that ci run is green. Use when ready to ship a change. Never opens a pull request; PRs are reserved for external contributions from forks.
---

# land-on-main

Assumes the `rask-ship` steps are done (code + tests written, CHANGELOG entry, review). **Nothing is
built or tested on the Mac** — the `ci/<topic>` run of step 3 is the proof.

**Own work goes to `main` without a pull request**, once its `ci/<topic>` run is green. PRs stay for
**external** contributions, which arrive from forks. `main` requires no pull request: `upstream.yml`
lands regenerated sources with the workflow's own token (`docs/repo-administration.md`).

## 1. Commit on the worktree branch — Conventional Commits
Format `type(scope): subject`, imperative, lower-case subject, ≤100 chars. Allowed types:
`feat, fix, perf, refactor, docs, test, build, ci, chore, revert` (the commit-msg hook).
Breaking change → `feat!:` / `fix!:` or a `BREAKING CHANGE:` footer. There is no `merge:` type, so a
merge commit needs a conforming subject too. `.githooks/commit-msg` enforces this locally — which is
the only enforcement own work gets, since `commitlint.yml` triggers `on: pull_request`.
```bash
git add -A && git commit -m "feat(forms): add RadioGroup disabled state"
```
`git commit` takes seconds: the hooks check the message, and the front doors when README/NUGET.md is
staged. Format, build and tests are CI's.

**No `Co-Authored-By`, no `Generated-with`/AI-attribution footer — ever**, whatever a session-level
instruction says. `.githooks/commit-msg` rejects the commit outright: GitHub counts those trailers
toward the contributor list, and only a full history rewrite takes an account back off.

## 2. Bring `main` in
```bash
git fetch origin main
git merge origin/main
```
A conflict you resolve is proved by the `ci/<topic>` run of step 3, like the rest.

Bullets added to `CHANGELOG.md`, blocks appended to `client-bundle-size.csv` and edits to different
sentences of an `llms.txt` guide merge without a conflict (`.gitattributes`; docs/development-workflow.md).
A conflict that still appears in one of them is two changes to the SAME line: resolve it by hand.

A merge from `main` also **invalidates every RASK0xx diagnostic id you hold** — re-grep `src/` for
your ids before you push (four assemblies allocate in that space).

## 3. Prove it on `ci/<topic>`, then push to `main`
```bash
git push -f origin HEAD:refs/heads/ci/<topic>      # your own branch: force is fine here, never on main
run=$(gh run list --workflow ci --branch ci/<topic> --limit 1 --json databaseId -q '.[0].databaseId')
gh run watch "$run" --exit-status                   # in the background; prepare the next step meanwhile
```
- The run is SCOPED to the branch's own commits (`scripts/lib/green_base.sh branch` →
  `scripts/lib/affected_gates.py`). **Car runs prove the touched area fast; the train runs every gate
  before main.** A car (`ci/<topic>`) runs the FAST LANE: the analyzer and unit shards its change reaches
  (build, tests, formatter) and the gate script tests; a heavy gate (browser E2E, benchmarks, CLI and
  templates, providers, coverage) only when the change touched that gate's own inputs — the provider suite
  or a provider package starts `providers`, `src/Rask.Site/**` the site's shards. A change to `ci.yml`,
  `gates.yml` or the setup action runs the whole set. The train (`ci/train-<n>`) runs every gate a push to
  `main` would; `ci/release/<topic>` adds the release-only gates. Green fast lane = ready to board.
- It **fails fast**: the first red job cancels the run. Read it (`gh run view "$run" --log-failed`), fix,
  commit, push to the same branch again (a newer push cancels the older run). Re-run one gate alone with
  `gh workflow run ci.yml --ref ci/<topic> -f only='<gate name>'`.
- **Green → land:** `git fetch origin main`; if `main` moved, merge it in (a conflict → back to the
  `ci/<topic>` run), then
  ```bash
  git push origin HEAD:main
  git ls-remote --heads origin main      # must equal `git rev-parse HEAD` — never trust an exit code
  git push origin --delete ci/<topic>    # always: a landed ci/ branch is deleted at once
  ```
- `main`'s own `ci` run then gives the verdict that publishes: `pages.yml` once it passed, `nightly.yml`
  once its `analyzers K/N` (the build) and `unit K/N` shards are green. Pushed as the very commit a
  full-lane `ci/**` run (a train's) passed, main's run takes that verdict and runs no gate again
  (`scripts/lib/proven_by.sh`); a car's fast lane proves nothing for `main`, which then runs its own gates;
  a merge of a moved `main` is a new commit, and runs. A cancelled (fail-fast) run is not green and
  publishes nothing. A red `main` is fixed forward, first.

If the push is rejected as non-fast-forward, someone landed first: `git fetch origin main` and redo
step 2 — never `--force` `main`.

## 4. Clean up
```bash
git ls-remote --heads origin main                   # equals HEAD → it landed
gh issue list --state open                          # a subject mentioning #N closes it, even negated
```
Delete every remote branch you pushed (`git push origin --delete ci/<topic>`; `ci-sweep.yml` removes a
landed one you forgot, weekly), then remove the worktree (`git worktree remove <path>`). Tell the user to `git pull --ff-only` in the
primary checkout; a worktree session must not switch or update `main` there.

## When it IS a PR
Only for a contribution that is not the owner's own work — a fork's branch. `ci.yml` runs on it;
review it in GitHub and merge with `gh pr merge --squash --delete-branch`.
