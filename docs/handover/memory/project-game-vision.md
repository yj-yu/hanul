---
name: project-game-vision
description: Youngjae's goal for the 동양 판타지 게임 project - Steam commercial release, Three Kingdoms style strategy + battlefield general control, pixel art, world-fusion fantasy, real-time multiplayer
metadata:
  type: project
  modified: 2026-11-28T11:41:56.054Z
---

Goal stated by Youngjae on 2026-11-28 (thread "동양 판타지 게임 계획 세우기"):
- Reference: the YouTube channel @ThreeKingdomsReimaginedGame (Three Kingdoms style: lead a house, order officers, field battles and sieges, officer duels, results carry back into the campaign; unreleased, Steam wishlist stage).
- Wants the same idea but much larger: strategy/campaign layer + the player directly controls their own general on the battlefield while commanding troops.
- Pixel art ("도트"), graphics easy to produce by code, very scalable architecture.
- World-fusion fantasy: China/Korea/Japan/Middle East/Europe cultures blended into one world, similar to real cultures but with different, unique names. Open world with "living in the world" appeal.
- Real-time multiplayer: many people join the same world at once.
- Platform: Steam, commercially viable. Must be "very fun"; asked to research existing games/platforms.

Research done 2026-11-28: direct genre neighbor is Sword & Banner (Bitrot Games, pixel-art Mount & Blade x Total War, single-player only, planned Q1 2027). Anvil Empires (Siege Camp) targets ~1000 players per battle only via a custom engine, so thousand-player battles are out of reach for a small team at first.

Proposed stack (pending Youngjae's confirmation): Godot 4 + C#, GodotSteam, server-authoritative zone servers for the persistent world and instanced battle servers, starting at 2-16 players per battle.

**Why:** Every later thread needs this vision to make consistent design and tech choices.
**How to apply:** Keep the game original (own names, world, art), design multiplayer and Steam export in from the start, grow scope in stages (vertical slice -> Steam playtest/Next Fest -> Early Access). See [[user-youngjae-preferences]].
