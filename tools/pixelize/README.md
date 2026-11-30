# pixelize — 이미지를 작은 도트 그림으로

Any picture (concept art, a Higgsfield render, a photo) to a small pixel sprite with a limited palette.

```bash
python3 tools/pixelize/pixelize.py in.png out.png                       # 32x32, 16 colours
python3 tools/pixelize/pixelize.py in.webp out.png --size 48 --colors 12 --scale 8
python3 tools/pixelize/pixelize.py art/ out/ --fit                       # a whole folder, pad instead of crop
python3 tools/pixelize/pixelize.py in.png out.png --palette palette.hex  # map onto fixed colours (hex list or a PNG of swatches)
```

How it works: centre crop to a square (`--fit` pads with transparency), average each target cell in linear
light weighted by alpha, cells under half coverage become transparent, k-means in OKLab picks the palette
(farthest-point start so small bright accents survive), nearest-neighbour `--scale` copy for previews.

`web/index.html` is the same conversion as a single page that runs in the browser (published as the Claude
artifact 도트 축소기). Game assets that ship still come from the generators listed in CLAUDE.md; use this for
references, drafts and one-off icons, then palette-snap with the generator's ramps.
