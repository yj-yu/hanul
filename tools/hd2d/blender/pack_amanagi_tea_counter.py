"""Pack the transparent Blender render into the 48×18 tea counter atlas cell."""

import argparse
import json
from pathlib import Path

from PIL import Image


RAMP = (
    (49,29,22),(72,40,28),(101,57,36),(135,77,49),(171,106,68),(198,130,85),
    (38,44,46),(61,69,69),(90,103,100),
    (184,149,86),
)
GLAZE = ((50,86,79),(72,125,109),(126,167,141))


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output",type=Path)
    out=parser.parse_args().output.resolve()
    with Image.open(out/"amanagi-tea-counter-flat-render.png") as source:
        raw=source.convert("RGBA")
    sprite=raw.crop(raw.getchannel("A").point(lambda a: 255 if a>=65 else 0).getbbox())
    scale=min(45/sprite.width,18/sprite.height)
    sprite=sprite.resize((round(sprite.width*scale),round(sprite.height*scale)),Image.Resampling.BOX)
    sprite=sprite.crop(sprite.getchannel("A").point(lambda a: 255 if a>=105 else 0).getbbox())
    flat=Image.new("RGBA",(48,18))
    origin=((48-sprite.width)//2,18-sprite.height)
    for y in range(sprite.height):
        for x in range(sprite.width):
            r,g,b,a=sprite.getpixel((x,y))
            if a>=105:
                # The very small cups lose chroma where the downsampler
                # combines glaze with wood. Keep identified cool pigment.
                pigments=GLAZE if g>=r+17 and b>=r+7 else RAMP
                matched=min(pigments,key=lambda c: 2*(r-c[0])**2+3*(g-c[1])**2+(b-c[2])**2)
                flat.putpixel((origin[0]+x,origin[1]+y),(*matched,255))
    assert flat.size==(48,18) and flat.getbbox()[3]==18
    assert set(flat.getchannel("A").tobytes())=={0,255}
    assert sum(g>r+15 and b>r for r,g,b,a in flat.get_flattened_data() if a)>=4
    flat.save(out/"amanagi-tea-counter.png")
    meta={"version":2,"pieces":{"f_tea_counter":{"x":0,"y":0,"w":48,"h":18,"feet":18}}}
    (out/"amanagi-tea-counter.json").write_text(json.dumps(meta,indent=2)+"\n",encoding="ascii")
    for ext in ("glb","png"):
        (out/f"amanagi-tea-counter.{ext}.import").write_text('[remap]\n\nimporter="keep"\n',encoding="ascii")
    contact=Image.new("RGBA",(600,216),"#766653")
    with Image.open(out/"amanagi-tea-counter-preview.png") as orbit:
        contact.alpha_composite(orbit.resize((300,214),Image.Resampling.LANCZOS),(0,1))
    contact.alpha_composite(flat.resize((288,108),Image.Resampling.NEAREST),(306,53))
    contact.save(out/"amanagi-tea-counter-contact.png")
    print(f"48×18 hard alpha feet=18 visible bounds={flat.getbbox()}")


if __name__=="__main__":
    main()
