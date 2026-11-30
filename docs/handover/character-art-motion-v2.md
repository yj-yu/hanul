# Character art and motion v2

Latest direction (2026-11-30): slightly cute but very cool, stronger fantasy silhouettes, shorter than the previous six-head figures, visible equipped gear, better motion. This supersedes the old six-head target, not the deterministic sim rules.

## Art target
Start with 4–4.5 heads for ordinary humanoids; allow distinct body types and peoples. Keep the 40x40 frame contract initially. Enlarge expressive heads and shoulders, shorten legs, use readable large clusters, hue-shifted materials and selective outlines. Generals get distinctive silhouettes, asymmetrical armour, crests and capes; avoid uniform recolours as the sole distinction. Preserve original culture names and fantasy identity.

## Motion contract
Keep the existing 11 frame indices stable. Prototype motion in SpriteComposer with anticipation, planted feet, coordinated hand/weapon movement, directional follow-through, cape lag and readable recoil. Do not shift the grip independently of the hand. Verify mounted and riderless units, giants, shields, long weapons, fall and death frames. Additional run/cast/idle frames require an explicit atlas version and client fallback. Do not change simulation hit timing for visual polish.

## Equipment
Resolve equipped item IDs to optional visual metadata (weapon, helmet, body, cape, accessory or mount), with culture defaults for missing mappings. Reuse CommanderArt and SpriteGen rather than replacing the genetic appearance system. Cache by visual kit and palette plus atlas revision; bound memory, preserve portrait likeness. Never imply unavailable equipment is equipped; keep visuals presentation-only.

## Acceptance
Generate before/after contact sheets at native 1x and nearest-neighbour 3x, covering seven cultures, multiple sexes/body types, mounted and non-human figures and all 11 frames. Check clipping, grip/saddle alignment, leg outlines, frame jitter, role readability and distinct gear. Regenerate all affected committed atlases and run CI; screenshot town, map and battlefield. Do not ship a new generator without matching generated assets. References: LPC modular layering, CC0 Superpowers Medieval Fantasy and LuizMelo Medieval Warrior motion studies; verify individual asset licenses before importing. Reference techniques, not copied proprietary art.

## Sequence
1. Visual prototype and contact sheet, then lock proportion/anchor contract.
2. Regenerate parts and atlases; compare motion and frame silhouettes.
3. Equipment visual metadata and commander cache integration, with fallback.
4. Motion timing and effects in client; accessibility/low graphics options.
5. Verify actual gameplay and share a playable release.
