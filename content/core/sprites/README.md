# Sprite parts

Every unit sprite is composed by `tools/Hanul.SpriteGen` from the parts named in the unit's `sprite`
block (`body`, `helmet`, `weapon`, optional `shield`, `mount`, `cape`, and `head` to replace the human head
with a people's own, such as `fox_head` or `giant_head`) and coloured with the palette and skin of the unit's
culture or people. Parts are plain text grids on a 40x40 canvas, facing right; the client flips them to face left.

## Directional character art

Keep the original art sheet intact. Import new game sprites into 40×40 pixel cells. A 16-column,
8-row source holds four characters in 8×4 quadrants. Within each quadrant, rows are front-right walk, rear-right walk, front-right action, and
rear-right action. Each row has eight steps. Keep the pose anchor, equipment, and ground contact
consistent. Use the first attack pose as the idle guard. The client reflects the right-facing art for
the two left-facing directions.

Attach the [eight-pose walk reference](../../../tools/spritepaint/references/walk-phases.png)
alongside the character or style reference for every new generation. Use the humanoid or quadruped
row as appropriate. Both directions should show alternating foot contacts and passing poses on a
fixed ground line. Gameplay plays all eight poses in sequence. Test the eighth pose returning
to the first, with compact steps and subtle foot lift. The client locks the upper layer across
the sequence. Commanders use the idle pose for that layer so starting and stopping do not move
the head and shoulders. Travel art keeps the whole painted pose when the join would detach a part
of the upper body. Retain a neutral idle and keep the hand and gear attached in every pose.

For a new combat sheet, author a distinct wind-up, active weapon pose, follow-through, and return
to guard. The silhouette must show the swing, thrust, draw, or release appropriate to the unit's
equipment. For a ceremonial or travel sheet, use the character's own gesture or tool action instead.

Run `tools/spritepaint/import_motion_grid.py` with `--columns 16 --rows 8 --rows-per-unit 4 --columns-per-unit 8 --cell 40`.
Choose `--key cyan` or `--key magenta` to match the backdrop. Use `--source-order interleaved` when
the original alternates walk and action rows for each view. Review the JSON beside the transparent
PNG for empty, repeated, or cropped cells. If weapons cross a divider but each actor remains
independent, `--recover-components` can recover the whole pose. Check its exit code and report
before packing. A merged, cut, or ambiguous row stops the import.

Pass the four file stems in panel order to `tools/spritepaint/pack_directional_preview.py --units`
and set `client/assets/sprites/directional40` as the destination for battle art. The renderer
prefers these sheets and falls back to `preview32/`. All commanders use uniform scaling so
their proportions match the authored art. The `--preview-sprites-32=rear` flag
forces rear art for inspection.

The packer also accepts the existing 32×32 and 32×40 layouts. The four representative portrait files under
`client/assets/portraits/` are `hero_hanmoe_m_128.png`, `people_barga_128.png`, `people_haein_128.png`,
and `people_moraeiri_128.png`, in panel reading order. Personal campaign commanders continue to
use `CommanderArt`, which resolves the sprite row and palettes from each person's portrait and genes.

For new commander art, use a slender standing humanoid proportion of roughly 4.5–5 heads. At a visible height
of 33–35 px, keep the head, including hair, about 7–8 px high. Carry the same head size across front,
rear, walk, and attack poses. Show rank through an upright stance, a strong shoulder line, restrained
insignia, and the representative portrait's eyes, expression, and equipment. Preserve distinctive
species anatomy, such as ears, horns, or muzzles, when applying the proportion.

`tools/spritepaint/pack_travel_directional.py` packs an idle and eight walk frames per direction for
the played adult hero. New files live under `client/assets/sprites/directional40/` as
`story_<culture>_<sex>_front.png` and `story_<culture>_<sex>_rear.png`. Campaign fields, wild ways, and
towns select the view from the direction of travel and reflect the right-facing frames to face left.

File format: `#` comment lines, optional `@offset x,y` (where the grid's top-left lands on the canvas),
mount-only `@rider dx,dy` (how far the rider shifts), `@hide-legs` (everything below the rider's hips is left out;
the mount draws the rider's leg on its flank) and `@coat #rrggbb` (the colour behind
`o`/`O`; without it a built-in table by mount name applies), then the rows. A head may say `@lift n` (it sits n rows
higher than a man's, so hats and helmets rise with it) and a body `@hand dx,dy` (its front hand is that far from a
man's, so the weapon moves to it). A cape marked `@planted` keeps its place
when the unit is mounted instead of rising with the rider, for standards planted at the saddle.

| Char | Colour role            | Char | Colour role                 |
| ---- | ---------------------- | ---- | --------------------------- |
| `.`  | transparent            | `k`  | outline (culture dark)      |
| `s`  | skin                   | `S`  | skin shade                  |
| `b`  | culture base           | `B`  | base shade                  |
| `d`  | base highlight         | `l`  | culture light               |
| `c`  | accent 1               | `C`  | accent 1 shade              |
| `h`  | accent 2               | `H`  | accent 2 shade              |
| `m`  | metal                  | `M`  | metal shade                 |
| `w`  | wood                   | `W`  | wood shade                  |
| `e`  | eye                    | `o`/`O` | mount coat / shade       |
| `E`  | eye highlight (white)  | `p`  | cheek blush (skin + pink)   |
| `L`  | back leg (base shade)  | `R`  | front leg (base)            |
| `u`  | undyed linen           | `U`  | linen shade                 |
| `n`  | hair (culture dark, warmed brown) | `N` | hair highlight     |
| `g`  | grey hair              | `y`/`Y` | straw / straw shade      |
| `f`  | back boot (dark leather) | `F` | front boot               |

Proportions are a grown person's, about six heads tall: on the canvas a man's head is rows 11-15 (columns 17-22,
one-pixel eye at column 20, row 13, the nose one column out), the neck row 16, the torso rows 17-24 with the belt on
24 and the hands on row 25 at columns 15 and 24, and the legs rows 26-37 over boots on 38. The bodies, heads, hair,
beards, hats, helmets, capes and mounts are drawn by `tools/spritepaint/figures.py` (edit the generator, then run
it and the sprite generator); weapons, shields and hand tools are hand-drawn grids with their grip at the front hand,
canvas column 24, row 25. Reference sheets for the look are in `tools/higgsfield/library/figures/`.

Legs marked `L`/`R` and boots `f`/`F` swing in the four walk frames, turning about the hip (the foot moves two pixels). Frames per sheet: idle, walk 0-3, wind-up, strike, dead, follow-through, flinch, falling (the first eight keep their old order). Swords and clubs turn about the hand, spears and lances thrust, bows and slings recoil.
Every soldier sheet carries four rows, one look each, so a squad is not a line of twins: other skin tones, the
accents swapped (plume, sash and shield face change colour), iron instead of bright steel on the last two, and on the
third row the helmet's `<helmet>_v2` part and the second and fourth rows the weapon's `<weapon>_v2` part when one is drawn (keep a weapon variant the same size with its grip in the same place). The client picks a soldier's row from their id.
Add a new look by adding a part file and naming it in a unit's `sprite` block; no code changes needed.

## Townsfolk

`folk.json` lists the outfits of ordinary people: each look names a `body`, a `hat` (a `hair_*` part, a hat, or
`bare`) and a `tool` held in the hand, and who wears it (`male`, `female`, `any`). The generator composes every
look for every culture into `client/assets/sprites/units/folk_<culture>.png`, one row per look with the usual eight
frames, in the culture's colours and with the head its soldiers wear; on a fox or jackal head the `hair_*` parts give
way to the ears the culture's general wears. The atlas lists the looks under `folk`.

Walkable towns, estates and roads use the modern role sheets in `client/assets/sprites/directional40/`.
Pack a checked civilian grid with `tools/spritepaint/pack_directional_preview.py --work` to keep the idle,
eight walk poses and eight work poses in each direction.
Use `folk_<culture>_<role>_<front|rear>.png` and optionally insert `_female` or `_male` after the role.
Each 40 px cell has one idle, eight walks and eight job or gesture poses in that order per palette row.
Local role art has priority. For an unpainted role, a matching culture's `commoner` preserves ears, muzzle
and tail before the shared outfits are considered. Lords and captains keep the campaign commander art.


## Commanders

`commanders_<culture>.png` holds every general's figure: eight looks from the general's kit (rows 0-7), then for human
cultures one bare-headed row per portrait hair style (`hair_*` parts, rows from 8; the atlas lists them under
`commanders.hairRows`, and `commanders.hairOf` maps a portrait hair style to its part). The client's `CommanderArt`
picks the row that matches the person's portrait and repaints skin, hair and the main cloth colour (`recolour`) with
the portrait's own, so a general's figure on the map, the battlefield and in town matches their face.
