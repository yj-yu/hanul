---
name: hanul-minor-lords
description: Minor lords / lordships (PR #48, 2026-11-29): five_continents is the default new-game board with 20 courts + 23 영주령 = 43 factions; rules, where the code lives, tests that pin world_war at 7.
metadata:
  type: project
  modified: 2026-11-29T15:41:51.360Z
---

Youngjae (2026-11-29 15:23) saw only 2 factions: the new-game card led with border_war. PR #48 fixed it.

- **Content:** `scenario.minorLords {perCulture, regionsPerLord, holds, names {0}}` — only five_continents has it (2/5/2, "{0} 영주령"/"Lordship of {0}"). world_war and border_war deliberately have none: many tests assume world_war = 7 courts.
- **Sim:** `CampaignSetup.MinorLords` seats lords in walled towns farthest (hops) from the culture capital, never touching another lord, + 1 neighbour; deterministic from content (seed-independent). Minor factions are appended after the main courts (FactionOf(culture) still returns the main court). `Faction.Seat/Minor` (hashed); `CapitalOf` and AI `Capital()` use the seat; lords open at peace, +15 opinion with same-culture courts.
- **Client:** `CampaignSetup.DefaultScenario` = five_continents is first on NewGamePanel (shows "N세력"), HeroSetupScene default, title tag; lords get hue-shifted culture colour and capital-style banner (`_seats` in CampaignScene).
- **Measured:** 60 days seed 1, map tick 0.81 ms; 5/23 lordships swallowed, some grow to 6-8 regions.
- **Ideas:** vassalage (lords swearing to the kin court), lord portraits/houses, a Hanul-only many-lords board.

Screenshots: /mnt/project-files/screenshots/factions/. See [[hanul-five-continents]].
