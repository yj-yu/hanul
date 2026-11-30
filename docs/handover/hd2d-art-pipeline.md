# Hanul HD-2D asset pipeline

User direction: compact expressive fantasy sprites, Octopath-inspired spatial depth and lighting, modern UI, lightweight rendering. Reference techniques only; never import proprietary Octopath art.

## Candidate intake (not downloaded or approved)
| Source | Candidate | License to verify on downloaded archive |
|---|---|---|
| https://quaternius.com/packs/medievalvillage.html | Modular village | CC0 |
| https://quaternius.com/packs/ultimatenature.html | Trees, rocks, plants | CC0 |
| https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | Strategy terrain and structures | CC0 |
| https://kenney.nl/assets/nature-kit | Low-poly nature | CC0 |
| https://polyhaven.com/ | Material textures | CC0 |
| https://ambientcg.com/ | Material textures | CC0 |

Use only verified commercial redistribution and modification rights; prefer CC0. Free price does not imply these rights. Record source URL, author, version, download hash, original license text, modifications, destination and attribution in THIRD_PARTY.md or linked manifest. Quarantine uncertain or mixed-license assets. No paid services without approval. Do not bulk import entire libraries into the shipped game.

## Conversion contract
Keep raw downloads outside runtime assets. Normalize scale, orientation and ground-contact pivots; remove duplicate geometry; use modular glTF meshes, culture-specific roof and ornament variants, and atlas materials. Use consistent NW key light, cool shadows, warm highlights, selective outlines for sprites, clustered pixel texture details and nearest filtering. Keep characters on a 40px atlas contract initially with 4–4.5-head proportions. Retain gear anchors and distinguish peaceful walk from combat.

Blender Python/headless conversion should be reproducible: input hash, tool version, parameters, output hash. Use original procedural recoloring, material changes and silhouette variations; retain source lineage. Do not train on assets without appropriate training rights. Optional Blender MCP/ComfyUI only after local setup; no assumption of access.

## Pilot and release gate
One town and adjoining field in optional Godot 3D presentation; orthographic camera, Sprite3D, depth and contact shadows, simple modular terrain. Existing deterministic 2D simulation coordinates, collision and save contracts remain authoritative. Existing renderer remains fallback. Compare 1x and enlarged screenshots, moving sprites, occlusion, day/night, picking and transitions. Benchmark frame time, memory and draw calls on low/standard modes before scaling. No claim of imported assets, tested visuals or playable HD-2D until actual verification.
