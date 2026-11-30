---
name: hanul-action-menu
description: Interaction menu + one action registry + offline embedding search (PR #50 merged 2026-11-29): ActionCatalog, intents/actions content, sense.bin distilled from e5-small-ko-v2, ActionMenu UI on "/", how to extend.
metadata:
  type: project
  modified: 2026-11-29T15:53:07.128Z
---

Youngjae (2026-11-29 15:22 UTC): life-sim-style interaction menu, recommend what is needed, small language embedding
model so typed wishes find similar actions, conversational UI, merge the many lists into a few big categories.

**Registry (shared/Hanul.Shared/Actions):** `ActionCatalog.Build(world, ActionContent)` = every activity, interaction,
venture + built-in verbs (`content/core/actions`, verb or hotkey id). Six `ActionCategory`: Talk, Work, War, Rule, Travel,
Life (activities: wilds=Travel, paid/crime=Work, office=Rule, else Life). Intents (`content/core/intents`, 34) carry
examples ko/en, links (effects "silver+", venues, skills, specials, ids, kinds gamble/venture) and needs (stats silver,
stress, fame, heat, hunger, fatigue, companions, friends, unmarried, masterless, relation). `ActionAdvisor.Options/
Recommended` (one pick per need). `ActionSearch` = max(entry facets, intent facets - 0.04), 0.85 cos + 0.3 letter Dice;
letters only when no model. Generator: `tools/sense/content.py` (edit tables there). Schemas + content-check rules added.

**Model:** HF is blocked; teacher taken from npm `@jee1/memento-embedding-e5-small-ko-v2` (Apache-2.0, base MIT).
`tools/sense/distill.py` makes a Model2Vec/tokenlearn-style static table (Hangul + 30k Latin pieces, PCA 256, ridge 0.01
refit on all content/UI/docs text, int8) -> `client/assets/sense/sense.bin` 9.3 MB, pure C# `SenseModel` (Viterbi
unigram). Held-out eval (`tools/sense/evaluate.py`): top-1 68%, top-3 90% (teacher 78/95). Export presets include
`assets/sense/*`. THIRD_PARTY.md row + licence files in the folder.

**Client:** `Ui/ActionMenu.cs` (ring of six petals + list + talk box), `CampaignRun.Actions.cs` (`RunAction`),
`CampaignScene.Actions.cs`. Hotkey `map.act` = "/" ; TownView PersonMet/VenueEntered now open the menu (old TownPanel
still on T). Screenshot flags `--act[=words]`, `--act-person[=words]`, `--act-venue=market`. Shots in
/mnt/project-files/screenshots/action-menu/.

**After #50:** group words/icons come from `CommandDock.Title/IconOf` via `ActionText.Group` (Rule->Realm), map.act sits in
the Life dock menu, fade uses `UiTheme.Quick`. Town: right-click a person opens the menu at once, hover shows a hand and a
cream ring (`TownView.NpcAt`); left-click walks over then talks. Merging main: ui.csv conflicts are easiest by taking
main's file, running extract.py and refilling `en` from the branch's copy.

**Next ideas:** click people on the map/People panel to open the menu, per-group dock entries that open the menu on a group, more built-ins as other threads add systems
(callings, hub ActNow, souls talks), optional local LLM for free replies (presentation only).
