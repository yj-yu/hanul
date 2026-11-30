---
name: hanul-hero-month-flow
description: 장수제 main flow (2026-11-29): hero mode is the default new game, 8-day months, morning/afternoon/evening agenda run by the sim, month ledger, HeroScreen (Q) opening every month; rules and files.
metadata:
  type: project
  modified: 2026-11-29T14:37:47.203Z
---

Youngjae (2026-11-29 14:14): "메인 화면 진행 자체를 개선, 삼국지 장수제처럼, 입지전처럼, 더 복잡하고 현실같고 넓게". Shipped in thread "장수제 중심으로 메인 진행 바꾸기" (branch claude/project-thread-yeefl4).

**Sim** (`sim/Hanul.Sim/Campaign/CampaignWorld.Agenda.cs`, `People/AgendaCommands.cs`, tests `CampaignAgendaTests`):
- Month = DaysPerYear/12 = 8 days (a third of a 24-day season: 초/한/늦 + season). `MonthIndex/MonthOfYear/YearOf/MonthStart` include `_daysBeforeStart` so months follow the calendar (border war starts in autumn).
- `SetAgendaCommand` (player = hero id): 3 `AgendaSlot`s (None/Activity/Serve/Visit/Rest). Parts open at 8/13/18; each part has a window up to the next part (evening to BedHour 22). A part busy with the one before starts later in its window; it is skipped only when the window closes (reason kept in `PartWhy`/`LastSkip`, codes via `CampaignWorld.SkipCode`). Jobs <16 h that would end after 23h are "late"; evening rest is cut to bedtime (otherwise the hero never slept: busy at 22 blocks BedDown).
- Serve (출사): needs Faction>=0, not ruler, standing in the court's land; 6 h, merit 1-2 (governance check), stipend 1+rank from treasury, ruler relation. Visit (교유): random callable person in the same region, charm check, relation +1/+4 both ways. Rest: stress -3, fatigue -15.
- Month end (`AgendaDaily`, after DailyNeeds): every hero in `_daily` gets `HeroAgenda.Close` -> `MonthReport` (done/skipped/served, deltas of silver, fame, merit, stress, skills, victories, abilities, met) and event `MonthBegan`. Agenda is created on `ClaimHero` with Needs. Hash/save after manors.
- `StandingOf(person)` -> HeroStanding ladder Drifter/Chief/Captain/Retainer/Officer/Lord/Governor/Ruler.

**Client:** `HeroScreen` (client/src/Campaign/HeroScreen.cs): person column (portrait, abilities, purse/merit, needs), month column (3 slots, picker, ledger), road column (ladder + next step, ties, dues), door buttons pressing map hotkeys. Opens at game start and on every `MonthBegan` (map pauses; Space = "이 달을 보낸다" runs at SleepSpeed 32; Esc leaves map paused). Key `hero.sheet` Q. R = recommended plan (serve/train/visit by standing). `CampaignRun.MonthName`, `PlannedAgenda`, `MonthTurns`. NewGamePanel defaults to Hero ("장수제 · 한 사람의 일생 (추천)"), order Hero/Court/Skirmish. Flags `--hero-screen`, `--hero-plan`.

Screenshots: /mnt/project-files/screenshots/hero-life/.

**Next ideas:** hero independence/rebellion from a fief, court-appointed posts for courtiers (governor/general offers), monthly events on the screen, travel planning across many regions, FaceArt portrait once the faces PR lands. Related: [[hanul-hero-mode]], [[hanul-hero-setup-town-daily]], [[hanul-town-life]], [[hanul-service-missions]].
