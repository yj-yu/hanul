---
name: hanul-world-clock
description: One world clock for every campaign screen (2026-11-30, thread "Let time flow on its own with speed control"): WorldClock speeds/holds/budget, AutoPauseRules, TimeBar, settings, rules for new screens.
metadata:
  type: project
  modified: 2026-11-30T11:28:35.642Z
---

Youngjae (2026-11-30 11:08): "세월 흐름도 체계적으로 관리하고 속도를 조절할수 있으면서 자동으로 흘러가도록" + keep layering content deeply.

**Shared (engine-free, tested in `WorldClockTests`):** `shared/Hanul.Shared/Time/`
- `WorldClock`: player pause + levels 1-4 = 16/64/256/1024 ticks per real second (day 3m45s / 56s / 14s / 3.5s; level 1 = the old Speed 8). `ClockHold` flags (Event, Encounter, Story, HeroScreen, Menu, Battle) stack; `Floor` (sleeping hero -> `SleepLevel` 3). `Advance(delta, step, overBudget)` drops ticks it cannot run (no backlog, max catch-up 0.25 s), stops mid-frame when an auto-pause fires, tracks `Lag`.
- `AutoPauseRules.Classify(world, event, faction, focusPerson)` -> War/Offer/Family/Danger/Month/Discovery; `Calendar(world, from, to)` -> Season/Year; `Defaults` = War|Family|Offer|Month|Danger.
- `WorldDate.Of(world, tick)`: year, StrifeYear (= StrifeBase + calendar years passed, so 난세 year turns with the calendar), season, third of season (month), hour/minute.

**Client:** `CampaignRun.Time` (replaces the old `Speed` int; frame budget 10 ms, 6 ms on LowGraphics), `CampaignRun.Time.cs` (WatchStop per event in StepOnce, WatchCalendar; `MonthTurns` = AutoPause has Month), `CampaignScene.Time.cs` (HoldClock each frame from visible windows, ShowTime), `TimeBar` (x 508, y 47, 128x50, above the info panel which now starts at y 100), `TimeText`. Keys map.pause Space, map.speed1-4. Settings page GameMenu Page.Time ([time] speed, auto_pause in settings.cfg). New/loaded wars open paused unless autoplay/screenshot/--speed. HeroScreen "send month" sets level max(level,3). `MonthName` now says "난세 N년 한가을".
Screenshot flag `--clock-stop=war|family|...`.

**Rule:** new screens never pause by setting speed; add a `ClockHold` and set it in `HoldClock`, and test "paused" with `!run.Time.Running`.

**Ideas next:** CK-style speed-up of AI thinking at high speeds (Think every N ticks), date-stamped alerts list, per-kind stop toasts with jump-to, time-of-day ambience tied to the bar.
Related: [[hanul-hero-month-flow]], [[hanul-campaign-client-scene]].
