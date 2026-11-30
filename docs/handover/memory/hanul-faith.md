---
name: hanul-faith
description: Faith, piety and renown system (2026-11-30, CK-style): content generator, sim rules and constants, AI, FaithScreen (Shift+F), test pitfalls, Godot label sizing gotcha.
metadata:
  type: project
---

Shipped 2026-11-30 on branch claude/project-thread-c3t9d9 (commit 474ac2f sim + client follow-up), for Youngjae's ask to add 명성·신앙·종교 modelled on CK2/CK3 ([[feedback-english-and-ck-reference]]).

**Content** `tools/faith/content.py` (edit it, not the JSON): 6 families (skyvein, firstfire, spiritways, wheel, oldroots, unlit), 23 faiths (3 heresies: peoples_mandate, hedgewise, clear_flame; black_moon is secret), 37 tenets. Holy sites = 4 regions spread over the faith's cultures' regions; in the 60-region world scenario many faiths have none (their cultures' regions are absent). check.mjs: every culture starts in exactly one faith.

**Sim** `CampaignWorld.Faith.cs`: own per-day random stream (never the main one). FaithTick 10 days, month 30. Piety levels 0/50/150/350/700/1400, renown (Fame) 0/40/100/200/400/800. ConvertAt 600 (300 flipped back too fast). Rite 150 silver, cooldown 48 days. Pilgrimage 50 silver/24 days; a non-ruler hero must stand at the site and finishes at once. Holy war = HolyWarPiety 150 x tenets, adds ClaimKind.Holy then PressClaim; needs hostility >= 2 and no truce. Hostility 0 one faith / 1 astray / 2 heathen / 3 abhorrent (pluralist -1, zealous +1). Council 7th seat chaplain (Keeper of Rites), bloc clergy, law group faith (state_faith / honoured_rites / many_faiths). InitFaith runs before InitState so starting approvals include faith.

**Client** `FaithScreen` pages: My Faith / All Faiths / Lands & Wars; flag `--faith=0..2`; keys R rite, P pilgrimage, H holy war, A atone, Enter convert. Council now 4x2 cards when >6 seats; estates list only non-zero causes.

**Godot gotcha:** a Label sized before it is in the tree (or before clip/autowrap is on) grows to its one-line width and never shrinks, so text spills in English. Add the label to its parent first, then set ClipText/Autowrap, then Size (see FaithScreen.Text/Wrapped).

**Gap:** tools/sense/distill.py needs scipy + tokenizers + a teacher model; sense.bin was not re-distilled for the 3 new actions (typed search still reaches them through the faith/govern intents). Related: [[hanul-court-state]], [[hanul-intrigue]], [[hanul-temperament]].


**Myth link (2026-11-30, after PR #133):** each faith family names its creation telling (`myth` = core:lore/myth_parting_<sky|fire|spirit|wheel|roots|unlit>, FAMILY_MYTHS in tools/faith/content.py; validated in sim + check.mjs). `CreationMythOf(faith)`; finishing a pilgrimage teaches the site's local family telling, else the next unheard one (RevealMyth -> TeachLore). FaithScreen: myth line on the world page, M opens the codex at it (LoreRequested -> OpenCodex).
