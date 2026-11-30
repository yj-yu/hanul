---
name: hanul-temperament
description: Temperament layer (2026-11-30, step 1 of the personality/behaviour/local-LLM plan): 8 facets, 98 quirks, 13 voices, how they are drawn, drift and used.
metadata:
  type: project
  modified: 2026-11-30T01:11:59.468Z
---

Youngjae (2026-11-30 00:49Z): deepen personalities, pre-author behaviour as data, optional local LLM; graphics stay low-cost but world/feel should beat existing games. Plan: (1) temperament, (2) behaviour library (reactions x facets, habits, quirk talks), (3) optional client-only local LLM (Ollama/OpenAI-compatible localhost) with persona cards; LLM output reaches the sim only as the player's own commands.

Step 1 rules:
- Facet enum in sim (Courage, Compassion, Ambition, Honor, Curiosity, Temperance, Sociability, Piety), -100..100, stored in Soul.Facets (sbyte[8]); content/core/facets only names the ends. Quirk/voice/aim facet refs use bare names ("courage").
- Generator tools/souls/temper.py writes facets/quirks/voices; aim facet weights live in tools/souls/content.py FACETS (weight per 50 facet points).
- Drawn once in EnsureSouls -> EnsureTemperaments from a per-person stream (_soulSeed ^ TemperStream ^ (id+1)*golden), so no world RNG shift. Half own roll, half parents' average, then trait leans, 2-3 quirks (1/3 chance per parent to inherit one; no quirk whose likes another dislikes), quirk nudges /2, voice by facet leans.
- Drift: Remember() counts Soul.Fresh; TemperDaily (start of SoulsDaily, sequential) applies small nudges per memory kind.
- Uses: Compatibility = TemperFit (marked facets |>=40| alike +2 / opposed -2..-3, shared quirk likes +2 each up to 3, grates -2) + old trait rules; AimWeight facet term; Meet quarrel fuse -30 for intemperate, duel "hot" by courage>=60 / temperance<=-50, blocked by temperance>=60; officer volunteer odds + courage/5 + honour/10.
- Client: PeoplePanel 관계도 shows 기질/말투, facet gauges (■□), quirk lines, 취향이 통함/어긋남 vs the player; 이곳 사람들 rows show nature words.

Related: [[hanul-souls]], [[hanul-sim-test-pitfalls]].

Steps 2-3 (2026-11-30): behaviour library (tools/souls/behaviour.py: reactions per MemoryKind x facet conditions -> Remark log + stress; habits per quirk daily 1/3 via per-person-day stream DayRandom; taste talks tone Taste with likes, chosen when (Day+a+b)%2==0 and both love a tag). CK3-style AiPersonality (People/AiPersonality.cs, world.PersonalityOf, not stored) drives CampaignAi: Outmatched(world, army, hostile) margin 1.1x-1.4x by general boldness; war target weakness/opinion, peace weariness, alliance, gift, faction answers, murder plots. AgainstNature(person, NatureAct) adds stress (murder/war/gift). Youngjae 2026-11-30: LLM/LoRA deferred (keep an intent->command seam), reference CK2/CK3 wikis for mechanics only, English edition must read naturally. Next ideas: dread vs boldness, stress levels, army delegation + typed orders.

Steps 4-5 (2026-11-30, commit cb8c40d): Soul.Dread (baseline from low compassion, vengefulness, Cruel; drifts +-1 every 4th day; FearOf = dread - boldness, Terrified 60 / Intimidated 30) blocks faction joining and sweetens faction answers; murder +15 dread. Army.Delegated + DelegateArmyCommand; CampaignAi.ForDelegated(faction, player) runs only delegated armies (client adds it for the player's court). shared/Hanul.Shared/Orders/OrderParser turns a typed sentence (region/general names + verbs march/halt/raid/delegate/recall, "모두" = all) into commands; ActionMenu.Ask tries CampaignRun.GiveOrders first. This is the LLM seam: a future model only needs to emit Order records.
