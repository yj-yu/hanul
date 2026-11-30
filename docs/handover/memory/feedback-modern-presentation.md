---
name: feedback-modern-presentation
description: Youngjae's directions of 2026-11-29 02:12-02:17Z - feel like a current indie game (lighting, particles, smooth motion, tweened UI, shake, modern HUD), modern indie presentation and many strategy elements steer every cycle; the cute chibi look was REVERSED 2026-11-30 (grown-up ~6-head figures)
metadata:
  type: feedback
---

# "좀 최신 게임처럼, 너무 뒤떨어지지 않고" + "도트 자체는 귀여운 느낌" + "전략 요소도 많이" (2026-11-29)

Second message (02:17Z): "그래 최신 인디게임 정도로, 그리고 도트 자체는 귀여운 느낌이 되도록, 전략 요소도 많이 넣어서
재미있게 하고". So: (1) modern indie presentation, (2) cute pixel art - the unit sprite generator should move to
cute proportions (bigger rounder heads, 2-px eyes, short legs; helmets re-fitted; sheets regenerated), (3) more
strategy: planned list - flank/rear-attack morale shock, forest ambush, army stances (forced march, forage, fortify),
diplomacy (alliance, truce, tribute), map fog and scouting.

Youngjae's words, relayed by the coordinator with this reading: keep the pixel art, but reach the presentation level
of a modern indie game: lighting, particles, smooth animation, tweened UI, screen shake, a modern HUD and font, and
convenience features. Coordinate with the art thread ([[hanul-art-tools]]) for any art this needs.

**Why:** the project aims at a commercial Steam release; a flat, static pixel game reads as old even with good
systems underneath. Presentation now ranks with gameplay depth in the standing "keep raising quality" order
([[feedback-autonomous-expansion]]).

**How to apply:** every slice that touches a screen should leave it more alive than before (interpolated motion,
tweens on panels and notices, feedback effects on hits/orders, atmosphere by time and season, post-process vignette and
grading). First slice started 2026-11-29: battle juice (shake, hit flash, dust/blood particles, tick interpolation),
post-process layer, tweened UI, campaign time-of-day and weather, title fade. Keep the integer-scaled 640x360 look and
the deterministic sim untouched: all of it is presentation-only in client/src.

**Reversed 2026-11-30 05:21Z**: Youngjae: "지금 도트 캐릭터들이 너무 귀여워서 이상한 느낌… 대두캐릭터… 일반 사람 느낌인게 낫겠어". Characters are now
grown-up, ~6 heads tall, cool rather than cute (PR #146, [[hanul-figure-proportions]]). Do not reintroduce chibi proportions.
