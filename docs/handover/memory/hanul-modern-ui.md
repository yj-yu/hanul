---
name: hanul-modern-ui
description: Modern UI passes (PR #52/#97/#109, 2026-11-29/30), UI principles doc, next-up button: UiTheme tokens, big-menu CommandDock with MenuGroup per hotkey row, draggable/filterable panels, Youngjae's menu-hierarchy direction.
metadata:
  type: project
  modified: 2026-11-29T16:05:54.911Z
---

Youngjae (2026-11-29 15:58): "도트 작업을 아주 잘 해야돼. 그리고 여러 메뉴도 좀더 직관적으로 큰 메뉴에서 나눠지도록 해." Menus must branch from a few big top-level menus, not many flat buttons/keys.

What shipped in PR #52:
- `client/src/Ui/UiTheme.cs`: the design tokens (surfaces, hairlines, radii 8/5/5/20/3, spacing 2-12, motion 0.12/0.20/0.35). `UiKit.Box` draws every piece as a flat or glass box; `UiTheme.Modern=false` goes back to the painted kit.
- `CommandDock` (client/src/Ui) replaces the map's button row with seven menus: Talk, Work, War, Realm, Travel, Life, System (대화·관계 … 시스템). These match the action menu's six groups from PR #50, plus System.
  - Each `HotkeyDef` has `Group: MenuGroup.X`. `OnBar` now means "listed in its menu".
  - A test fails when a map command has no group.
  - Screenshot flag: `--dock=war`.
- The court, realm and town panels have:
  - `PanelChrome.MakeDraggable` (drag the header; double-click recenters);
  - `FilterField` (Ctrl+F, bottom right; filters rows by their cell text);
  - `QuickMenu` (right-click a row to list the action-bar buttons).
- "/" is left for the action menu (PR #50).
- Pitfall: a LineEdit sized in its initializer gets stretched to 31px on the first layout pass. Pin its Size on Ready.

PR #97 (2026-11-30):
- New `PanelChrome.TabStrip`/`PaintTabs` give pill tabs to the people book (I).
- City (Shift+N) has drag, filter and the quick menu. The hero sheet (Q) can be dragged.
- `ActionBar` grows upward; pass `reserveRight: 0` when the panel has no filter.
- Hero setup shows real ability bars.
- `FillActions` treats a long entry or one with a comma as a rule, not a button, and capitalizes English labels.
- Pitfall: a Label built with `Widgets.Text` grows to its text before ClipText takes hold. Set `label.Size = size` again after AddChild.

PR #109 + next PR (2026-11-30):
- In battle, the four stratagems fold under one 작전 button.
- hash and fps lines show only with `--debug-hud`.
- `SceneFade.Go` fades between scenes.
- `docs/ui-principles.md` is exported from the Claude Doc "천추 UI 원칙" (https://claude.ai/artifact/2r7uxu8QqFPj1tvMYwa8kx). It holds the eight principles and the per-screen checklist; CLAUDE.md points to it. Edit the doc, then re-export (export takes the tab id, not the body node).
- The "다음 할 일" button (`Ui/NextUp.cs`, `CampaignScene.NextUp.cs`) sits beside the portrait. Key "." (Period). Screenshot flag `--next-up`.
- The kit's Widgets.Button pads to about 30 px tall. Trim ContentMarginTop/Bottom on duplicated styleboxes for top-bar buttons.

PR #120 (merged) and PR #138 (2026-11-30):
- `BattleOddsEstimator` (sim/Battle/BattleOdds.cs) is a read-only Lanchester estimate from the real blow formulas. In command mode, `BattleOddsCard` shows the verdict and reasons by the cursor. Screenshot flag `--odds`.
- `Ui/Terms.cs` is a glossary for tooltips (`Explain`, `Annotate`).
- Youngjae (05:14): "버튼이 너무 많은데 적용 안되는건 숨기거나 활성화 되었을때 추천으로". `CommandDock.Applies` is fed by `CampaignScene.Applies.cs` (`CommandApplies(id)`); it hides inapplicable commands and empty doors. `Openings()` there adds "지금 할 수 있는 일" to the next-up list. The battle order bar shows only "전체" until a squad is chosen.
- A new map command needs a rule in `CommandApplies` if it only sometimes applies.
- Youngjae (05:31) said the chronicle repeated too much. `ChronicleBook` (client/src/Campaign) folds repeats into ×N within 3 days, sorts events by topic and weight (`ChronicleRules`), and keeps routine news off the map log. `ChronicleView` opens with Z or a click on the log: entries grouped by day, with tabs, search and a routine toggle. Flag: `--chronicle`. PR #138 (merged 2026-11-30) also covers the odds preview and fewer buttons.
- March preview (PR #163): `CampaignScene.MarchPreview.cs` draws the planned route and a `Ui/PreviewCard` (reusable cursor card) with length, owner and foes vs ours (Outmatched margin); flag `--march-preview=REGION`.
- CI's 30-min test timeout can cancel a PR run; the full suite takes about 12 min locally.

**Next ideas:** the battle bar could become grouped menus too; use the dock for the town/realm sub-pages; send pixel-art quality work to the pixel-art thread ([[hanul-pixelart-thread]]). See also [[hanul-ui-kit]].
