"""Animate the approved two-row sheet of 40px Hanmoe pixel characters."""

import argparse
from pathlib import Path

from PIL import Image, ImageDraw


SIZE = 40
PHASES = [(-3, 0, 0), (0, 1, -1), (3, 0, 0), (0, -1, 1)]
# (rear stride, near stride, rear lift, near lift, upper-body bob)
MALE_PHASES = [(-2, 2, 0, 0, 0), (0, 1, 2, 0, 0),
               (2, -2, 0, 0, 0), (1, 0, 0, 2, 0)]


def pose(sprite, split_y, split_x, stride, lift_side, bob):
    frame = Image.new("RGBA", sprite.size)
    frame.alpha_composite(sprite.crop((0, 0, SIZE, split_y)), (0, bob))
    for y in range(split_y, 39):
        reach = (y - split_y) / (38 - split_y)
        for x in range(SIZE):
            pixel = sprite.getpixel((x, y))
            if pixel[3] == 0:
                continue
            side = -1 if x < split_x else 1
            shift = round(side * stride * reach)
            lift = round(reach * 2) if side == lift_side else 0
            dst_x, dst_y = x + shift, y + round(bob * (1 - reach)) - lift
            if 0 <= dst_x < SIZE and 0 <= dst_y < SIZE:
                frame.putpixel((dst_x, dst_y), pixel)
    return frame


def male_pose(sprite, split_y, rear_stride, near_stride, rear_lift, near_lift, bob):
    frame = Image.new("RGBA", sprite.size)
    frame.alpha_composite(sprite.crop((0, 0, SIZE, split_y)), (0, bob))
    for start, end, stride, lift in ((0, 20, rear_stride, rear_lift), (20, SIZE, near_stride, near_lift)):
        for y in range(split_y, 39):
            # Keep the boot together through the step, with a smaller displacement at the knee.
            reach = min(1.0, (y - split_y) / (36 - split_y))
            dx, dy = round(stride * reach), round(lift * reach)
            for x in range(start, end):
                pixel = sprite.getpixel((x, y))
                if pixel[3] and 0 <= x + dx < SIZE:
                    frame.putpixel((x + dx, y - dy + round(bob * (1 - reach))), pixel)
    return frame


def travel_coat(sprite, woman):
    dressed = sprite.copy()
    draw = ImageDraw.Draw(dressed)
    ink, shade, wool, light, lining = "#181f2d", "#2c4449", "#4c7470", "#82a29a", "#a85340"
    # Replace the rear shoulder and sleeve with a soft coat. Leave the head and the near hand intact.
    shoulder_y = 14 if woman else 13
    draw.polygon([(15, shoulder_y), (20, shoulder_y + 1), (18, 21), (16, 24),
                  (12, 25), (10, 23), (11, 17)], fill=ink)
    draw.polygon([(15, shoulder_y + 1), (18, shoulder_y + 2), (16, 21), (14, 23),
                  (11, 23), (12, 17)], fill=wool)
    draw.line([(14, shoulder_y + 2), (13, 19), (12, 21)], fill=light)
    draw.line([(16, 19), (15, 22), (13, 24)], fill=shade)
    # Long split hem and visible lining give the traveler a distinct silhouette below the shared belt.
    draw.polygon([(13, 26), (21, 26), (21, 30), (18, 33), (13, 34), (11, 33)], fill=ink)
    draw.polygon([(14, 27), (20, 27), (18, 31), (13, 33), (12, 32)], fill=shade)
    draw.line([(15, 27), (14, 30), (13, 32)], fill=wool)
    draw.line([(18, 30), (17, 32), (14, 33)], fill=lining)
    draw.line([(15, 26), (21, 26)], fill=lining)
    return dressed


def change_build(sprite, width_factor):
    head_end = 12
    anchor_x = 21
    shaped = Image.new("RGBA", sprite.size)
    shaped.alpha_composite(sprite.crop((0, 0, SIZE, head_end)))
    # Gradual taper at the neck keeps the face pixel-identical across builds.
    for y in range(head_end, SIZE):
        factor = 1 + (width_factor - 1) * min(1, (y - head_end) / 5)
        for x in range(SIZE):
            source_x = round(anchor_x + (x - anchor_x) / factor)
            if 0 <= source_x < SIZE:
                shaped.putpixel((x, y), sprite.getpixel((source_x, y)))
    return shaped


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("out", type=Path)
    args = parser.parse_args()
    source = Image.open(args.input).convert("RGBA")
    if source.size != (SIZE * 3, SIZE * 2):
        parser.error("expected two rows of three 40x40 sprites")
    args.out.mkdir(parents=True, exist_ok=True)
    sequences = []
    labels = ("Red", "Jade", "Indigo", "Travel coat", "Slender", "Giant")
    for row, (name, split_y, split_x) in enumerate((("f", 35, 20), ("m", 30, 20))):
        for col, variant in enumerate(("red", "jade", "indigo", "coat", "slender", "giant")):
            col_in_source = col if col < 3 else 0
            still = source.crop((col_in_source * SIZE, row * SIZE, (col_in_source + 1) * SIZE, (row + 1) * SIZE))
            if variant == "coat":
                still = travel_coat(still, name == "f")
            elif variant == "slender":
                still = change_build(still, 0.78)
            elif variant == "giant":
                still = change_build(still, 1.30)
            if name == "m":
                leg_y = 33 if variant == "coat" else split_y
                frames = [still] + [male_pose(still, leg_y, *phase) for phase in MALE_PHASES]
            else:
                frames = [still] + [pose(still, split_y, split_x, *phase) for phase in PHASES]
            strip = Image.new("RGBA", (SIZE * len(frames), SIZE))
            for index, frame in enumerate(frames):
                strip.alpha_composite(frame, (index * SIZE, 0))
            strip.save(args.out / f"hanmoe-{name}-{variant}-walk.png")
            sequences.append(frames)

    preview = []
    for index in range(1, 5):
        canvas = Image.new("RGB", (1056, 380), "#29353e")
        draw = ImageDraw.Draw(canvas)
        for n, frames in enumerate(sequences):
            tile = frames[index].resize((160, 160), Image.Resampling.NEAREST)
            canvas.paste(tile, (n % 6 * 176 + 8, n // 6 * 175 + 4), tile)
        for col, label in enumerate(labels):
            draw.text((col * 176 + 64, 354), label, fill="#f1e4ce")
        preview.append(canvas)
    preview[0].save(args.out / "hanmoe-walk-preview.gif", save_all=True,
                    append_images=preview[1:], duration=140, loop=0)


if __name__ == "__main__":
    main()
