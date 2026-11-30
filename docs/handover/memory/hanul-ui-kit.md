---
name: hanul-ui-kit
description: Hanul's painted UI kit (PR #1) and readable-UI pass (PR #22, 2026-11-29) - fonts, canvas_items stretch, mouse action bars, AddAction hook, gotchas, next ideas
metadata:
  type: project
  modified: 2026-11-29T04:56:50.846Z
---

# UI kit (PR #1 merged 2026-11-29, merge 548f352)

Youngjae (04:15Z): "UI를 좀 현대 인디게임처럼, 예쁘게" -> whole UI restyled.

- `tools/uipaint/paint.py --out client/assets/ui/hanul` paints 9-slice pieces (panel, panel_title with gold rule + corner knots,
  panel_glass, card, card_selected, well, button(+hover/pressed/disabled), button_primary(+hover/pressed), chip(_gold/_red/_jade),
  keycap, bar, tab, tab_active) and an 18-icon 9x9 sheet (silver food men morale fatigue sword crown clock castle heart bolt
  scroll star pause play map seal handshake) + kit.json (margins, content margins, shadow).
- Palette "ink and lantern": panel #252036, void #0d0b14, cream #f6ecd6, muted #9d92b8, gold #f0c45a, jade, vermilion. Mirrored in `UiPalette.cs`.
- `client/src/Ui`: UiKit.Box(piece)/Icon(name), Widgets (Text with TextStyle Title/Heading/Body/Small/Muted/Overlay, Panel, Skin,
  Button with juice, IconText, Chip, KeyHints("Q:집결|E:신명"), KeyCap, Bar, Portrait), UiFx (PopIn, SlideIn, Punch, Juicy; `Still=true` in screenshot runs).
- Screens on the kit: Title (button menu, embers), Campaign (`Campaign/CampaignHud.cs`, MapArea now 30,46,456,198, F1 help), CourtPanel
  (tabs, one label per cell), BattleHud/BattleTopHud, BattleResultPanel. UiSkin (Kenney) is legacy, no callers.
- Gotcha: set TextureRect.ExpandMode=IgnoreSize BEFORE Size in initializers or the texture's native size wins.

## Readable UI pass (PR #22 merged 2026-11-29, 992da73)
Youngjae: font too bold, intro weak, "UI가 매우 불편해, 계속 개선해".
- Stretch mode `canvas_items` (integer scale kept, window 1280x720 from main): text renders at window res. Scaled Labels go blurry: use font_size overrides, never Label.Scale.
- Fonts: Pretendard Regular (PixelFont.Large/Small) and SemiBold (Bold, all buttons), Song Myung (Title/headings), Galmuri9 kept as PixelFont.Pixel. OFL, in THIRD_PARTY.md, .import importer="keep".
- Widgets.InstallTheme(root) = tooltip theme (called in Main). Panels painted opaque.
- Title: BuildLogo (천추 + HEAVENSPIRE, glint shader, rule), one-per-launch skippable prologue (3 story lines), Reveal(); demo chip lives in BuildLogo.
- Campaign: bottom `_actions` button bar from "K:words|…" spec (buttons inject the hotkey), `CampaignHud.AddAction(label, icon, tooltip, onPress)` for other features, chip/stat tooltips, `NextStep` hint on the info card.
- Court: clickable tabs, footer keys -> buttons (+ "?" tooltip), ✕ close.
- Screenshots: /mnt/project-files/screenshots/ui-v2-*.png.

## Mouse-everywhere + hotkey table (PR #27 merged 2026-11-29, d851954)
- Keys: one table `client/src/KeyMap/HotkeyTable.cs` (scopes Map/ArmyMap/HeroMap/BattleCall/Battle/BattleGeneral), `Hotkeys.Match`, bars built from it with key captions; `HotkeyTableTests` (linked into sim tests) fails on clashes. Reserved: G codex, P manor. Namespace is KeyMap (not Input: that would shadow Godot.Input).
- `Ui.HotkeyButtons` (Make/ForKey/ForId), `Ui.PanelChrome` (ClickableTab, CloseButton, FillActions from a panel's " · " key line, ActionBar).
- Battle: order plate bottom-right (two rows), clickable cards/skill slots, HUD clicks don't swing (GuiGetHoveredControl).
- Map bar is an HFlow that wraps and shrinks the chronicle; speed chip click cycles pause/1/8/32.
- Prologue panels (assets/story) behind intro lines; `--play-intro` for screenshots. `ItemIcons` atlas (assets/icons) used in the treasury.
- Godot screenshot runs load the Debug build: run `dotnet build client/Hanul.Client.csproj` (no -c) before shots.

**Next polish ideas:** English layout check (--lang=en), scene transition wipe between map and battle, tooltip on hover for regions/units, minimap, animated number tickers, settings menu, mouse-clickable court tabs/rows.
