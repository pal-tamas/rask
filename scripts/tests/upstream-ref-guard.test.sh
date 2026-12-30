#!/usr/bin/env bash
# gate-inputs: ^\.github/workflows/upstream(-follow)?\.yml$
# A dispatch of upstream.yml from any ref (a ci/ branch, to prove something in CI) must write nothing. This reads both workflows and fails when a step or job that writes — `git push`, `gh workflow run`,
# `gh pr`, `gh issue`, `gh api` with a write verb, scripts/upstream/issue.sh, report.sh or watch.cs's wait and yield — does not sit behind
# `github.ref == 'refs/heads/main'` (its step's `if:`, or its job's), or when a job that calls
# upstream-follow.yml lacks it. In a reusable workflow github.ref is the caller's ref.
#
# Usage:  scripts/tests/upstream-ref-guard.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
cd "$root"

echo "==> upstream ref guard"
python3 -I - .github/workflows/upstream.yml .github/workflows/upstream-follow.yml <<'PY'
import re, sys

GUARD = "github.ref == 'refs/heads/main'"
WRITE = re.compile(r"git push|gh workflow run|gh (pr|issue) |gh api[^\n]*(-X|--method|-f |-F )|upstream/((issue|report)\.sh|watch\.cs -- (wait|yield))")
failures = []
checked = 0

for path in sys.argv[1:]:
    lines = open(path).read().split("\n")
    # Jobs: a 2-space key under `jobs:`; steps: a 6-space `- ` inside a job.
    jobs, cur = [], None
    in_jobs = False
    for i, l in enumerate(lines):
        if l.startswith("jobs:"):
            in_jobs = True
            continue
        if not in_jobs:
            continue
        m = re.match(r"^  ([\w-]+):\s*$", l)
        if m:
            cur = {"name": m.group(1), "start": i, "lines": []}
            jobs.append(cur)
        if cur is not None:
            cur["lines"].append((i, l))
    for job in jobs:
        text = job["lines"]
        steps_at = next((k for k, (_, l) in enumerate(text) if re.match(r"^    steps:\s*$", l)), len(text))
        header = "\n".join(l for _, l in text[:steps_at])
        job_guarded = GUARD in header
        if "uses: ./.github/workflows/upstream-follow.yml" in header:
            checked += 1
            if not job_guarded:
                failures.append(f"{path}: job '{job['name']}' calls upstream-follow.yml without {GUARD}")
        # Split steps.
        steps, step = [], None
        for ln, l in text[steps_at:]:
            if re.match(r"^      - ", l):
                step = {"at": ln + 1, "lines": []}
                steps.append(step)
            if step is not None:
                step["lines"].append(l)
        for st in steps:
            body = "\n".join(st["lines"])
            code = "\n".join(l for l in st["lines"] if not l.strip().startswith("#"))
            if not WRITE.search(code):
                continue
            checked += 1
            pre = body.split("run:")[0]
            if not (job_guarded or GUARD in pre):
                failures.append(f"{path}:{st['at']}: a step of job '{job['name']}' writes (push, gh write or issue.sh) without {GUARD}")
        # A job with no steps of its own, but a write in its header? (`uses:` jobs handled above.)

if checked == 0:
    failures.append("found no writing step or follow job to check: the test's patterns no longer match the workflows")

if failures:
    print("\n".join("  FAIL " + f for f in failures), file=sys.stderr)
    sys.exit(1)
print(f"  ok {checked} writing steps/jobs sit behind the main-ref guard")
PY
