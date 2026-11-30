---
name: hanul-art-tools
description: External art tools Youngjae connected for Hanul (Higgsfield MCP added 2026-11-29, Figma earlier) and the standing rule to spare credits - estimate cost first, low-res drafts, prefer open assets and the in-repo generators
metadata:
  type: project
---

# Art tools for Hanul

- **Higgsfield MCP** connected by Youngjae on 2026-11-29 ("힉스필드도 연결했어. 필요하면 2d 디자인이나 아트웍을 mcp 활용해서 하고, 크레딧 아껴가며 하자").
  Use for 2D design/artwork (portraits, unit concepts, people concepts) only when the in-repo generators
  (tools/Hanul.SpriteGen, tools/mappaint, PortraitArt) or free open assets ([[hanul-open-assets]]) can't do it.
  Spare credits: estimate the cost first (estimate_image_cost), draft at low resolution, batch asks.
  Works in the "Higgsfield로 게임 아트 만들기" thread (2026-11-29): pipeline is tools/higgsfield/ (README, style.json,
  requests/, fetch.py, library/*/manifest.json); see [[hanul-higgsfield-pipeline]].
- **Coordinator offer (2026-11-29):** new threads start with Higgsfield. When a list of truly needed generative art exists
  (subject, size, style prompt, save path), send it to the coordinator with message_coordinator; it opens an art thread
  that generates sparingly and commits the results.
- **Figma MCP** (generate_image) was used earlier for culture portraits; it has a generation limit that resets
  (amanagi v2 portrait still pending).

**Why:** the game is a commercial Steam release, so generated art must come from tools whose licence allows it,
and credits cost money.
**How to apply:** open assets and generators first, then Higgsfield/Figma for what they cannot draw; record every
external asset's source and licence in THIRD_PARTY.md.
