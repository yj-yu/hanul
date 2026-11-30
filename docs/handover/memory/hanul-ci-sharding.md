---
name: hanul-ci-sharding
description: CI sim tests run in 4 timed shards (PR #171, 2026-11-30) to stay under the 30-min job timeout; how to rebalance; plus the LowGraphics setting.
metadata:
  type: project
---

- PR #171 (merged 2026-11-30): ci.yml runs "sim, server and content checks" (build, content, i18n, server tests) plus a matrix job "sim tests (shard N/4)", each with a 25-min timeout. Before this, one job ran ~60 test-minutes and hit the 30-min cancel.
- `tools/ci/shard.py --shards 4 --index N` prints the dotnet test filter. Shards 1..3 list test classes by name; the last shard is "everything not listed" (so a new test class always runs somewhere, on shard 4).
- Timings live in `tools/ci/test-times.json` (107 classes, ~890 s per shard). Rebalance after big test additions: run the suite with `--logger trx`, then `python3 tools/ci/shard.py --update <file.trx>`; `--show` prints the balance. Longest single class: CampaignBloodTests (~350 s).
- If a shard nears 25 min, raise the shard count in both ci.yml's matrix and the `--shards` argument.
- Same PR: `GameOptions.LowGraphics` ([display] low_graphics; default on for CPU or non-mac integrated GPUs) turns off bloom/tilt and map sun relight, halves MapLife traffic, caps BattleFx at 400 particles. Map fps 17 -> 27 on the software renderer.

Related: [[hanul-ci-minutes]], [[hanul-release-quality]].
