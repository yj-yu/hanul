---
name: hanul-pixelize-tool
description: Image -> 32x32/16-colour pixel sprite tool (2026-11-30): tools/pixelize script + browser page, private artifact link, pixelize-image skill proposal, PR #143.
metadata:
  type: reference
  modified: 2026-11-30T05:28:03.124Z
---

- Script `tools/pixelize/pixelize.py` (Pillow+numpy): crop/`--fit`, linear-light box average, alpha <50% -> transparent, OKLab k-means (farthest-point start), `--palette` fixed colours, `--scale`, folder mode. PR #143.
- Browser page `tools/pixelize/web/index.html`, published as private artifact 도트 축소기 https://claude.ai/artifact/8H7ZFa9QPDbvhwBWy2CAZC (downloads capability for PNG save). Republish from that file path / URL.
- Skill `pixelize-image` proposed to Youngjae 2026-11-30 (save state unknown).
- Use for drafts/references only; shipped art still comes from the generators ([[hanul-pixelart-thread]]).
