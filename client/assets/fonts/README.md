# Fonts

| File | Source | Licence |
| --- | --- | --- |
| Galmuri11.ttf, Galmuri9.ttf, Galmuri11-Bold.ttf, Galmuri14.ttf | https://github.com/quiple/galmuri (v2.404) | SIL Open Font License 1.1, see OFL-Galmuri.md |

Galmuri is a Korean pixel font that also covers Latin, Japanese kana and the common Hanja/Kanji set, so one
font serves the whole UI at 1:1 pixel scale. It is loaded at runtime by `PixelFont.cs` with antialiasing,
hinting and subpixel positioning off; the `.import` files tell the Godot editor to keep the raw files.

Galmuri11-Bold is the heading weight and Galmuri14 (15 px) the title size of the UI kit (`client/src/Ui/`).

Since the second UI pass the reading text is Pretendard (Regular/SemiBold, OFL) and titles are Song Myung (OFL),
rendered at the window's resolution (`window/stretch/mode="canvas_items"`) with grey antialiasing; Galmuri stays as
`PixelFont.Pixel` for marks on the pixel grid.
