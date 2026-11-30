# Sprite parts

Every unit sprite is composed by `tools/Hanul.SpriteGen` from the parts named in the unit's `sprite`
block (`body`, `helmet`, `weapon`, optional `shield`, `mount`, `cape`, and `head` to replace the human head
with a people's own, such as `fox_head` or `giant_head`) and coloured with the palette and skin of the unit's
culture or people. Parts are plain text grids on a 24x24 canvas, facing right; the client flips them to face left.

File format: `#` comment lines, optional `@offset x,y` (where the grid's top-left lands on the canvas),
mount-only `@rider dx,dy` (how far the rider shifts), `@hide-legs` and `@coat #rrggbb` (the colour behind
`o`/`O`; without it a built-in table by mount name applies), then the rows. A helmet may use `@offset 4,2`
to rise two rows above the usual head top (tall crests and spires). A cape marked `@planted` keeps its place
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

Proportions are cute: on the usual `@offset 4,4` grid the head fills rows 2-10 and is ten columns wide
(3-12) with a two-pixel eye at rows 5-6, the torso rows 11-16 with the hands on row 14, and the legs rows
17-19. A helmet's brim sits on row 4, just above the eyes; a hood's sides run down to row 8. A weapon is
drawn on the full canvas with its grip at the hand on canvas row 18.

Legs marked `L`/`R` swing in the four walk frames. Frames per sheet: idle, walk 0-3, wind-up, strike, dead, follow-through, flinch, falling (the first eight keep their old order). Swords and clubs turn about the hand, spears and lances thrust, bows and slings recoil.
Every soldier sheet carries four rows, one look each, so a squad is not a line of twins: other skin tones, the
accents swapped (plume, sash and shield face change colour), iron instead of bright steel on the last two, and on the
third row the helmet's `<helmet>_v2` part and the second and fourth rows the weapon's `<weapon>_v2` part when one is drawn (keep a weapon variant the same size with its grip in the same place). The client picks a soldier's row from their id.
Add a new look by adding a part file and naming it in a unit's `sprite` block; no code changes needed.

## Townsfolk

`folk.json` lists the outfits of ordinary people: each look names a `body`, a `hat` (a `hair_*` part, a hat, or
`bare`) and a `tool` held in the hand, and who wears it (`male`, `female`, `any`). The generator composes every
look for every culture into `client/assets/sprites/units/folk_<culture>.png`, one row per look with the usual eight
frames, in the culture's colours and with the head its soldiers wear; on a fox or jackal head the `hair_*` parts give
way to the ears the culture's general wears. The atlas lists the looks under `folk`. The walkable town dresses its
courtiers, drifters and street crowd from these sheets; lords and captains keep the general's war gear.


## Commanders

`commanders_<culture>.png` holds every general's chibi: eight looks from the general's kit (rows 0-7), then for human
cultures one bare-headed row per portrait hair style (`hair_*` parts, rows from 8; the atlas lists them under
`commanders.hairRows`, and `commanders.hairOf` maps a portrait hair style to its part). The client's `CommanderArt`
picks the row that matches the person's portrait and repaints skin, hair and the main cloth colour (`recolour`) with
the portrait's own, so a general's figure on the map, the battlefield and in town matches their face.
