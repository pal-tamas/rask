# Rask skills

Committed, shareable playbooks for the recurring Rask workflows, one folder each with a `SKILL.md`.
`.claude/skills` is a symlink to this folder, so every assistant reads the same files. Read the
matching skill and follow it when a task fits — no need to be asked. The rules they assume are in the
root `AGENTS.md`.

| Skill | Use it when |
|---|---|
| [`rask-ship`](rask-ship/SKILL.md) | Before any commit — the definition of done (code + tests → CHANGELOG → review → prove on `ci/<topic>` → land on main). Nothing is built, tested or formatted locally. |
| [`land-on-main`](land-on-main/SKILL.md) | Landing a finished change: Conventional Commit, merge `origin/main`, push `ci/<topic>`, then `git push origin HEAD:main` once that run is green — never a PR. |
| [`rask-review`](rask-review/SKILL.md) | Reviewing a diff for security, performance, memory, and .NET/C# best practices. |
| [`add-html-tag`](add-html-tag/SKILL.md) | An HTML/SVG element or attribute missing or wrong in `Rask.Core` — refresh the MDN snapshot, a hand partial only for behaviour MDN cannot know. |
| [`add-diagnostic`](add-diagnostic/SKILL.md) | Adding a RASK diagnostic (descriptor + `https://rask.sh/docs/guides/diagnostics/` + test). |
| [`add-codefix`](add-codefix/SKILL.md) | Adding an IDE quick-fix (CodeFixProvider) for a RASK diagnostic in `Rask.Generators.CodeFixes` + test. |
| [`rename-public-member`](rename-public-member/SKILL.md) | Renaming a public Rask member across the whole repository in one Roslyn pass. |
| [`flux-component`](flux-component/SKILL.md) | A `Rask.Old` component exactly as Flux UI draws and behaves it — measure, write, prove with `flux parity`. |
| [`run-benchmarks`](run-benchmarks/SKILL.md) | Changing render/live-runtime hotpath — the benchmark evidence. |
| [`run-rask`](run-rask/SKILL.md) | Building, launching and driving `src/Rask.Site` (and the `/_rask` console) headlessly. |
| [`run-rask-cli`](run-rask-cli/SKILL.md) | Building and smoke-testing the `rask` CLI, including a real `rask new` on disk. |
| [`rask-seo`](rask-seo/SKILL.md) | Any change to the site, `docs/**`, README/NUGET.md, `llms.txt` or package metadata — search and AI-assistant discoverability. |
| [`upstream-follower`](upstream-follower/SKILL.md) | Something generated from or pinned to an upstream release — register it in `scripts/upstream/followers.json`. |
| [`check-dependency-updates`](check-dependency-updates/SKILL.md) | Auditing/bumping every dependency axis — NuGet and the pins Dependabot cannot see. |
| [`cut-release`](cut-release/SKILL.md) | Publishing a version (CHANGELOG promote + `vX.Y.Z` tag → `release.yml`). |

`rask-ship` is the orchestrator; the scaffolding skills (`add-html-tag`, `add-diagnostic`) hand
off to it. Each skill is self-contained so it works on a fresh clone.
