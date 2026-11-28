# Sprite parts

Every unit sprite is composed by `tools/Hanul.SpriteGen` from the parts named in the unit's `sprite`
block (`body`, `helmet`, `weapon`, optional `shield`, `mount`, `cape`) and coloured with the culture's
palette. Parts are plain text grids on a 24x24 canvas, facing right; the client flips them to face left.

File format: `#` comment lines, optional `@offset x,y` (where the grid's top-left lands on the canvas),
mount-only `@rider dx,dy` (how far the rider shifts) and `@hide-legs`, then the rows.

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
| `L`  | back leg (base shade)  | `R`  | front leg (base)            |

Legs marked `L`/`R` swing in the four walk frames. Frames per sheet: idle, walk 0-3, attack 0-1, dead.
Add a new look by adding a part file and naming it in a unit's `sprite` block; no code changes needed.
