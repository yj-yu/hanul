# Hanul — working rules for Claude

Hanul is a pixel-art, multiplayer, Eastern-fusion fantasy war game (strategy map + the player fights as
their own general on the battlefield). Godot 4 (.NET/C#) client, C# dedicated server, one deterministic
simulation core shared by both. Steam release is the goal. Design documents live in `docs/` (Korean).

## Commands

```bash
dotnet build Hanul.sln -c Release            # build sim, shared, server, bot
dotnet test Hanul.sln -c Release             # run all tests (must stay green)
dotnet test sim/Hanul.Sim.Tests --filter "FullyQualifiedName~Determinism"
dotnet run --project server/Hanul.Server -- --role battle --headless-ticks 2000 --seed 42
dotnet run --project server/Hanul.Server -- --headless-ticks 2000 --seed 42 --terrain river   # battle on a drawn battlefield (default: the flat benchmark field)
node tools/content-check/check.mjs content   # validate content packs against content/schema
python3 tools/i18n/extract.py                # sync client/assets/i18n/ui.csv with the client's Korean strings (--check in CI)
python3 tools/spritepaint/figures.py --content content                         # redraw the figure parts (bodies, heads, hair, helmets, mounts) at grown-up proportions
dotnet run --project tools/Hanul.SpriteGen -- --content content --out client/assets/sprites   # regenerate sprite sheets (commit the PNGs)
python3 tools/mappaint/paint.py --content content --out client/assets/maps   # repaint the campaign maps from the regions (commit the PNGs)
python3 tools/mappaint/ground.py --out client/assets/ground                     # repaint the battlefield ground tiles (painted textures in tools/mappaint/painted/ win) and decorations
python3 tools/higgsfield/sheet.py --atlas terrain                              # cut the Higgsfield terrain pieces (trees of every climate, stones, ruins) into client/assets/ground/hf/decor.png; they win over the painted decorations by name
python3 tools/mappaint/detail.py --out client/assets/maps                       # repaint the campaign map's close-up grain tiles (commit the PNG)
python3 tools/uipaint/paint.py --out client/assets/ui/hanul                      # repaint the UI kit (panels, buttons, chips, icons; commit the PNGs)
python3 tools/uipaint/resources.py --out client/assets/ui/hanul                  # cut the painted 24 px resource icons (silver, renown, prestige, piety, food ...; UiKit.Painted/SetIcon)
python3 tools/heraldry/charges.py --out client/assets/heraldry                  # cut the 32 painted heraldic charges into banner masks (Heraldry.cs weaves and flies the banners)
python3 tools/codexpaint/paint.py --out client/assets/codex                      # cut the painted codex vignettes (two packed Higgsfield sheets) into the codex's pictures, one or more per lore category
python3 tools/artsheets/cut.py                                                 # cut the packed 8x8 Higgsfield sheets (64 weapons, monsters, sell-swords) into pixel atlases: icons/armoury (item icons), bestiary/monsters (map beasts), bestiary/mercs (hired bands)
python3 tools/armoury/content.py --content content                             # regenerate the armoury's weapons and the great beasts that keep the finest (named as their armoury/bestiary pieces; tier 3 weapons are trophies only)
python3 tools/fxpaint/paint.py --out client/assets/fx                            # repaint the battle effects sheet (flame, smoke, dust, sparks, arrows) and the siege engines sheet
python3 tools/iconpaint/paint.py --content content --out client/assets/icons                    # paint 32 px icons for the items the painted atlas lacks (forged.png; commit it)
python3 tools/explorepaint/paint.py --out client/assets/explore                 # repaint the wide-world places (ruins, shrines, caves, milestones; commit the PNGs)
python3 tools/facepaint/paint.py --content content --out client/assets/faces    # repaint the generals' face parts (commit faces.json)
dotnet run --project tools/Hanul.SpriteGen -- --content content --face-preview /tmp/faces.png    # contact sheet of composed faces and families
python3 tools/higgsfield/bank.py --content content [--set 2] && python3 tools/higgsfield/sheet.py --atlas bank_<culture>   # portrait bank: 96 tagged painted busts per culture + 5 recolours each, WebP atlas (FaceBank matches genes to them)
python3 tools/explore/content.py --content content                             # regenerate site kinds, landmarks, feats, charts, customs, landscapes, road encounters
python3 tools/sense/content.py --content content                               # regenerate the action menu's intents and built-in actions
python3 tools/sense/distill.py --content content                               # re-distil the action-search embedding (client/assets/sense/sense.bin; commit it)
python3 tools/sense/evaluate.py                                                # score sense.bin on held-out wishes (top-1 / top-3 intent)
python3 tools/sense/transformer.py --out client/assets/sense                    # prune the e5 sentence transformer to the kept pieces (sense.onnx + sense.vocab; commit them)
python3 tools/townpaint/content.py --content content                            # regenerate town structures and the culture town styles (with each culture's ambience: grade, drift, street props)
python3 tools/higgsfield/sheet.py --atlas streets                              # cut the street props, outskirts farmland and square/avenue pieces (client/assets/town/hf/streets.png) from the Higgsfield sheets
python3 tools/state/content.py --content content                                # regenerate council seats, laws, estates (blocs) and their affairs
python3 tools/faith/content.py --content content                                # regenerate faith families, faiths (doctrines, holy sites, heresies) and tenets
python3 tools/culture/content.py --content content                              # regenerate the cultural ages and traditions (with their schemas)
python3 tools/manorpaint/harmony.py --content content                          # rewrite the estates' harmony rules (what each manor building likes to stand near)
python3 tools/reign/content.py --content content                                # regenerate the rulers' dilemmas (content/core/events/dilemma_*.json), ambitions and lifestyles
python3 tools/townpaint/culture.py --content content --out client/assets/town   # repaint each culture's town sheet (structures in three views, walls, paving, props, interiors; commit the PNGs)
python3 tools/townpaint/chatter.py --content content                            # regenerate the street talk of the towns (what townsfolk say, by topic and trade)
python3 tools/talk/content.py --content content                                 # regenerate the replies (what people say back to the hero, by voice, temperament, feeling and moment) and the voiced overheard talks
python3 tools/townpaint/finds.py --content content                              # regenerate the finds of the towns' hidden spots (venue "hidden" encounters, many tied to folktales)
python3 tools/townpaint/paving.py --out client/assets/town/paving                # cut each culture's painted town floor (street, square, lane, open ground) into seamless tiles (commit the PNGs)
python3 tools/townpaint/decor.py --out client/assets/town/decor                  # cut each culture's painted trees and street props (lamps, banners, carts, barrels...) into a sheet (commit the PNGs)
python3 tools/storypaint/paint.py --out client/assets/story                       # repaint the prologue scenes (commit the PNGs)
cd tools/story && python3 gen.py ../../content/core                               # regenerate the codex lore (folktales too), saga beats, story chains, eras, prologues and the folktale encounters
python3 tools/wilds/content.py --content content                               # regenerate the wild ways' kinds (beasts, gathering, dangers, tides) and the folk of the road (peddlers, caravans, bandits)
python3 tools/relics/content.py --content content                              # regenerate crafts, crafted items, relic titles and the artifact events
python3 tools/relics/tales.py --content content                                # regenerate the tales (martial-world and court events with tests of skill and chains)
python3 tools/relics/eventart.py --out client/assets/events                     # cut the painted event banners (two Higgsfield sheets) into the event window's pictures (commit the PNGs)
```

The Godot client (`client/`) is opened with the Godot 4 .NET editor; it is not part of `Hanul.sln`.

## Hard rules for `sim/` (the deterministic core)

- No `float`/`double` in simulation state or logic. Use `Fix64` and `FixVec2`. `Fix64.FromDouble`/`ToDouble` are for tests and presentation only.
- Randomness only from the world's `DeterministicRandom`, drawn in a fixed order. Never `System.Random`, `Guid`, or hash-code based decisions.
- Iterate in a fixed order: arrays, sorted lists, or ids in ascending order. Never iterate a `Dictionary`/`HashSet` to mutate state.
- No wall-clock time, no `DateTime`, no `Stopwatch` in simulation code. Time is the tick count.
- All state must be fed to `WriteHash` and round-trip through `Save`/`Load`. Add a determinism test when you add a system.
- Commands are the only input. They carry (Tick, PlayerId, Sequence) and execute in that order.
- The sim has no engine or network dependencies. Godot types never appear under `sim/`.

## Content rules

- Content is data: cultures, units, events, regions are JSON under `content/<pack>/`, validated by `content/schema/`.
- Ids are `namespace:category/name`, lowercase (`core:unit/hanmoe_archer`). Never hard-code an id in sim code paths that content should drive.
- Numbers that may have a fractional part are decimal strings (`"1.5"`) parsed with `Fix64.Parse`, so no float enters the sim.
- Sprites are generated: parts are text grids in `content/<pack>/sprites/parts/`, units name parts in their `sprite` block, and `tools/Hanul.SpriteGen` composes the sheets under `client/assets/sprites/` (CI checks they are regenerated). Townsfolk looks are listed in
  `content/<pack>/sprites/folk.json` and composed into one `folk_<culture>.png` per culture. Never hand-edit the PNGs.
- Faces are genes: every person carries `Character.Looks` (two alleles of twelve look genes, drawn from their own random
  stream, one from each parent for a child). `tools/facepaint/paint.py` paints children's 32x32 parts (and `bust.py` grown
  people's 64x80 half-body busts, turned three-quarters) and merges the culture
  styles of `content/<pack>/sprites/faces.json` into `client/assets/faces/faces.json`; `Hanul.Shared.Faces` picks and
  composes them; the client draws portraits with `FaceArt`. Never hand-edit faces.json; a new culture only needs a style.
- Actions are one registry: everything the player can do (activities, interactions, ventures, the built-in verbs of
  `content/<pack>/actions`) is an entry of `Hanul.Shared.Actions.ActionCatalog`, grouped into six categories and tied to the
  intents of `content/<pack>/intents`. The interaction menu (`client/src/Ui/ActionMenu.cs`, key `/`), recommendations and
  the typed search all read it. A new thing to do gets an entry there (or links from an intent), not a new list screen.
- Free talk is data: words typed to a person in the action menu are matched (telling words plus the e5 sentence
  transformer `sense.onnx`, warmed in the background with phrase vectors cached in user://, the sense.bin table until then) to a topic of
  `content/<pack>/topics` (`Hanul.Shared.Talk.FreeTalk`), and the person answers from the replies whose `on` names the
  topic, by voice, temperament, feeling, memories, aim and circumstances. Topics, ways of saying them and answers come from
  `tools/talk/topics.py` (run `tools/talk/content.py`); add held-out phrasings to `FreeTalkTests` with a new topic.
  Encoders sit behind `ISentenceEncoder`; ONNX lives only in `shared/Hanul.Sense`, never under `sim/`.
- Keys are registered: every map and battlefield key lives in `client/src/KeyMap/HotkeyTable.cs` (id, scope, key, Korean
  words, whether it is listed, and on the map which big dock menu it sits under: `MenuGroup` Talk/Work/War/Realm/Travel/
  Life/System). Handlers switch on `Hotkeys.Match(key, scope…)`, the map's `CommandDock` and the battle bar are built from
  the table, and `HotkeyTableTests` fails when two commands share a key in one active set or a map command has no menu.
  Add a row before adding a case.
- UI is built from the kit: `client/src/Ui` (`Widgets`, `UiKit`, `UiPalette`, `UiFx`) over pieces painted by `tools/uipaint/paint.py`. New screens use these instead of raw `StyleBoxFlat` colours or `UiSkin`; sizes, radii, colours and
  motion timings come from the tokens in `UiTheme` (which also draws the kit's pieces in the modern flat/glass look).
  List panels get `PanelChrome.MakeDraggable`, `FilterField` (Ctrl+F) and a right-click `QuickMenu`.
  Every new or reworked screen follows `docs/ui-principles.md` (the eight principles and the per-screen checklist).
- Campaign maps are painted: `tools/mappaint/paint.py` (relief stage in `relief.py`: heightfield, hillshade, depth-shaded sea, carved rivers, farmland) turns the regions of each scenario into `client/assets/maps/<scenario>.png` (snapped onto the hue-shifted ramps of `palette.py`), an id picture, a data picture (elevation, water, vegetation) and a sidecar JSON with the road curves; the client colours territory with one shader and animates water, seasons, snow and clouds with another (`CampaignMapArt`), moves the sun with the hour (relight from the elevation plus shadows cast over the heightfield) and lays the grain tiles of `detail.py` over the ground when zoomed in, and `MapLife` adds caravans, ships, smoke and birds. Never hand-edit those PNGs.
- The court's state is data: council seats and their duties, law groups and laws (ladders reformed one rung at a time
  with authority), and the estates of the realm (blocs) come from `tools/state/content.py`; the sim side is
  `CampaignWorld.State.cs` (its modifiers feed `FactionStat`, so they reach every realm number), the AI
  `CampaignAi.State.cs`, the screen `CouncilScreen` (Shift+C). Edit the generator, not the JSON.
- Faith is data: faith families, faiths (head, stance, clergy, pilgrimage, virtues and sins, holy sites drawn from their
  cultures' regions, heresies) and tenets come from `tools/faith/content.py`; the sim side is `CampaignWorld.Faith.cs`
  (piety and renown levels, conversion, fervour and heresy, heads of faith, excommunication, pilgrimages, holy wars as
  `ClaimKind.Holy` claim wars; tenet effects feed `FaithStat`), the AI `CampaignAi.Faith.cs`, the screen `FaithScreen`
  (Shift+F). Faith code draws from its own per-day random stream so it never shifts the main sequence.
- Culture is data: ages (opened by doctrines learned, each with tradition slots) and traditions (pillar, renown cost,
  realm modifiers, ground or age needs, the cultures that start with them) come from `tools/culture/content.py`; the sim
  side is `CampaignWorld.Culture.cs` (traditions feed `FactionStat` like doctrines; acceptance of each foreign culture a
  court rules grows monthly and sets the culture term of a region's order), the AI `CampaignAi.Culture.cs`, the screen
  `CultureScreen` (Shift+T).
- Towns are plans: `CampaignWorld.TownPlanOf(region)` draws a tile plan (streets, lanes, square, wall, gates, water) from
  the culture's `content/<pack>/townstyles` entry and puts `content/<pack>/structures` on lots; once the holder builds,
  moves, turns or pulls down (Build/Move/Clear/PaveInTownCommand) the plan is kept in the world and grows by itself.
  `TownView` draws it from `client/assets/town/<culture>.png` (painted by `tools/townpaint/culture.py`, pieces named
  `<structure>:<s|n|e>`) under the Higgsfield pieces in `client/assets/town/hf/`, which win by name for the south view.
- Time flows on one clock: `Hanul.Shared.Time.WorldClock` (`CampaignRun.Time`) runs every campaign screen (map, town,
  fields, manor, hero mode) with the player's pause, four speeds (Space, 1-4) and holds (`ClockHold`) that a waiting
  window sets; screens never keep their own pause or speed. What stops it by itself is `AutoPauseRules` (war, offers,
  family, danger, month, season, year, discovery; chosen in Settings → 시간 흐름); the time bar is `TimeBar`.
- The wilds between towns are data and state: every land link is a `Way` whose kind comes from `content/<pack>/wilds`
  (generated by `tools/wilds/content.py`, with `passers` for the folk of the road). `CampaignWorld.Wilds.cs` wears ways
  with traffic (발길), drifts game, keeps the satchel and the spirit beasts; `CampaignWorld.Roads.cs` sends travellers
  carrying goods between markets, raises and breaks bandit camps and hardens worn ways into highways;
  `CampaignWorld.RoadTolls.cs` keeps the courts' toll gates and the rewards on camps (taken up by bold drifters and captains);
  `CampaignWorld.Tides.cs` is the tide clock (a pure function of the tick). Both draw from their own random streams.
  The client walks a way in `FieldView.Way.cs` / `FieldView.Road.cs`.
- The player-facing title is 천추 / HEAVENSPIRE (key `천추` in the string table); "Hanul" stays the code name.
- Every player-facing string is bilingual (Korean default, English in Settings). Client code writes the Korean
  source text inside `Loc.T("…")` / `Loc.F("{0}에서 이겼다", …)` (the Korean is the key), content text through
  `.Names.Local()`, generated names through `person.Shown()`; then run `tools/i18n/extract.py` and fill the `en`
  column of `client/assets/i18n/ui.csv`. Josa helpers (`PeopleText.Subject` …) return the bare word in English.
  New culture name parts need `partsEn`/`suffixesEn` spellings.
- Korean display names go in `names.ko`, English in `names.en`. The original world names (천원, 한뫼, 아마나기, 카람사르, 엘드마르크, 자르가이, 마하디파) must not be replaced by real-world culture names.

## Code style

- C# 12, file-scoped namespaces, braces always, `_camelCase` private fields. Warnings are errors.
- Public types get a short XML summary saying what the type is for, not restating its name.
- Tests use xUnit; name tests as sentences (`CommandArrivalOrderDoesNotMatter`).
- Commit messages: imperative, English, one line summary; body explains why if non-obvious.

## Docs

- `docs/*.md` are exported copies of the Claude Docs design documents. Edit the Claude Docs and re-export rather than editing the copies.
- Prose for players and designers is Korean; identifiers, comments and commit messages are English.
