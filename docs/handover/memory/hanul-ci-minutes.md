---
name: hanul-ci-minutes
description: Actions stopped 2026-11-29 16:39 UTC because the private repo burned the 2,000 free monthly minutes in two days; where minutes go and PR #76 cutting them.
metadata:
  type: project
  modified: 2026-11-29T23:17:03.136Z
---

yj-yu/hanul is private on GitHub Free, so Actions has 2,000 min/month (Windows x2). Jobs failing in ~2 s with
"recent account payments have failed or your spending limit needs to be increased" = allowance used up, not a code bug.

Measured 2026-11-29 (runs before 16:45 UTC): ~2,120 billed min. The `dotnet test` step is ~15 min (peaks ~20),
1,681 min of the total; each tiny job bills a whole minute. Allowance resets 1 Dec 00:00 UTC (09:00 KST).

PR #76 (claude/project-thread-k0t109): ci only on non-draft PRs + workflow_dispatch (no rerun on main push),
content job merged into the sim job, docs/md-only changes skipped, export skips docs-only pushes. Youngjae made the repo PUBLIC 2026-11-29 23:17 UTC
(unlimited standard-runner minutes); PR #76 then kept CI on main too. Secret scan of all 357 commits found nothing.
The AI title-music draft (licence unverified) is now publicly visible. Next lever: speed up the test suite (find the slow tests).
Branch protection API is unavailable on this plan.

2026-11-30 03:15Z: Actions work again (repo public). PR runs pass (~20 min). Main runs used to be cancelled by cancel-in-progress; PR #110 (2026-11-30) made main CI and export run to the end (only PR runs cancel older ones).
