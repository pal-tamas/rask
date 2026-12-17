---
name: land-on-main
description: Land a finished Rask change on main — Conventional-Commit it on the worktree branch, bring main in, push it to a ci/<topic> branch, open a pull request from it, and fast-forward main to that sha once its ci run is green and the PR is accepted. Use when ready to ship a change. External fork PRs are reviewed and merged as before.
---

# land-on-main

Assumes the `rask-ship` steps are done (code + tests written, CHANGELOG entry, review). **Nothing is
built or tested on the Mac** — the `ci/<topic>` run of step 3 is the proof.

**Own work goes to `main` through a pull request from its `ci/<topic>` branch** (owner, 2026-12-17). The
PR costs no second run: `ci.yml` skips every job of a `pull_request` whose head is a `ci/**` branch of this
repository, so the PR shows the push run's checks on the same sha. It never goes through the merge button —
the coordinator lands it by pushing that exact green sha to `main` (fast-forward), and GitHub marks the PR
merged. External contributions from forks are unchanged (below). `main` itself requires no pull request:
`upstream.yml` lands regenerated sources with the workflow's own token (`docs/repo-administration.md`).

## 1. Commit on the worktree branch — Conventional Commits
Format `type(scope): subject`, imperative, lower-case subject, ≤100 chars. Allowed types:
`feat, fix, perf, refactor, docs, test, build, ci, chore, revert` (the commit-msg hook).
Breaking change → `feat!:` / `fix!:` or a `BREAKING CHANGE:` footer. There is no `merge:` type, so a
merge commit needs a conforming subject too. `.githooks/commit-msg` enforces this locally — which is
enforced again on the PR by `commitlint.yml` (`on: pull_request`): the PR title is a Conventional
Commit too, and neither title nor body carries an AI-attribution line.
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

## 3. Prove it on `ci/<topic>`, open the PR, then fast-forward `main`
```bash
git push -f origin HEAD:refs/heads/ci/<topic>      # your own branch: force is fine here, never on main
gh pr create --base main --head ci/<topic> --title "<type(scope): subject>" --body "<short why>"   # once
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
- **Green and accepted → land** (the coordinator does this, never a car on its own): `git fetch origin main`;
  if `main` moved, merge it in and push to `ci/<topic>` again (a conflict or a moved `main` → back to the
  `ci/<topic>` run), then push the exact green sha — never `gh pr merge`, which would make a new commit:
  ```bash
  git push origin <green-sha>:main      # fast-forward; GitHub marks the PR merged
  git ls-remote --heads origin main      # must equal `git rev-parse HEAD` — never trust an exit code
  git push origin --delete ci/<topic>    # always, AFTER main: deleted first, the PR closes unmerged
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

## External fork PRs
A contribution that is not the owner's own work arrives from a fork's branch (whatever its name). `ci.yml`
runs its full set on it; review it in GitHub and merge with `gh pr merge --squash --delete-branch`.
