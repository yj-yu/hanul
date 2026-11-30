#!/usr/bin/env python3
"""Write the request for the portrait bank: 48 tagged busts per culture, drawn 24 to a sheet.

The genetic faces (tools/facepaint) cannot reach painted quality, so grown people pick the nearest of a bank of
painted busts instead. Every cell of a bank sheet is ordered with its look spelled out (sex, age band, hair colour,
hair style, skin tone, beard), and those words are kept as the cell's tags; the client matches a person's genes
against the tags (FaceBank). Hair colours, styles, skins and beards are drawn from the culture's own face style
(content/<pack>/sprites/faces.json) so the bank looks like the people it stands for.

    python3 tools/higgsfield/bank.py --content content [--set 2] [--only cheonwon] [--quality low]

writes tools/higgsfield/requests/bank-<date>.json; submit it like any sheet batch, then cut each culture with
`python3 tools/higgsfield/sheet.py --atlas bank_<culture>`.
"""

from __future__ import annotations

import argparse
import json
import pathlib

HERE = pathlib.Path(__file__).resolve().parent

HAIR_WORDS = {
    "short": "short neat hair", "crop": "close-cropped hair", "topknot": "hair tied in a topknot",
    "spiky": "spiky tousled hair", "bald": "a shaved head", "side_part": "side-parted hair",
    "steppe": "a shaved head with one long scalp lock", "long_tied": "long hair tied low at the nape",
    "long": "long straight flowing hair", "hime": "long hair with a straight fringe and cheek-length side locks",
    "bob": "a chin-length bob", "wavy": "long wavy hair", "ponytail": "a high ponytail",
    "twin_buns": "two round buns", "braids": "two long braids", "curly": "curly hair",
    "mane": "a wild lion-like mane", "crest": "a feathered crest", "shaggy": "shaggy layered hair",
    "wolf": "a layered wolf cut", "swept_back": "long hair swept back", "half_up": "long hair half tied up in a knot",
    "side_long": "long hair with side-swept bangs", "updo": "an elegant updo with loose strands",
    "twin_tails": "long twin tails",
}
BEARD_WORDS = {
    "none": "clean-shaven", "stubble": "light stubble", "moustache": "a trim moustache", "goatee": "a goatee",
    "full": "a full short beard", "long": "a long beard", "chops": "sideburns", "braided": "a braided beard",
}
COLOUR_WORDS = {"darkbrown": "dark brown", "ash": "ash blond", "sea": "sea-green", "leaf": "leaf-green",
                "moss": "moss-green", "frost": "frost-blue", "navy": "deep navy", "flame": "flame-red",
                "jade": "jade-green", "sand": "sandy", "cream": "cream-white", "ochre": "ochre", "rust": "rust-red"}
# A second set (--set 2) gives every cell its own kind of charm, so the bank holds distinct characters, not one face
# in many colours. Each list is walked in order across a culture's cells; the tags keep it as "charm".
CHARMS = {
    "f": {
        "young": ["a cool aloof swordswoman with a sharp gaze", "a bright cheerful girl with a sunny grin",
                  "a gentle soft-spoken healer", "a sly clever schemer with a knowing smirk",
                  "a proud noble lady with a regal bearing", "a fierce warrior with a scar on the cheek",
                  "a shy bookish scholar holding a book", "a playful mischievous trickster winking",
                  "a serene shrine priestess with calm eyes", "a bold sea captain with a confident laugh",
                  "a melancholy poet with a faraway look", "a tomboyish hunter with a bow strap",
                  "an elegant court dancer in a graceful pose", "a hot-blooded young duelist",
                  "a cold beautiful assassin in dark clothes", "a wild free-spirited rider with windswept hair"],
        "mature": ["a stern disciplined officer", "a warm motherly innkeeper with a kind smile",
                   "a mysterious fortune teller with a veil pushed back", "a witty merchant with a ledger"],
        "elder": ["a dignified old matriarch", "a grizzled veteran captain", "a kindly old herbalist",
                  "a sharp-tongued old court lady"],
    },
    "m": {
        "young": ["a stoic silent swordsman", "a charming flirt with an easy smile", "a scholarly strategist with a fan",
                  "a hot-headed brawler with a cocky grin", "a noble prince-like heir", "a gentle giant with kind eyes",
                  "a sly smuggler with a crooked smile", "a calm monk with closed eyes", "a boastful hero with a big laugh",
                  "a brooding exile with a dark past", "a sharp-eyed archer", "a refined poet-official",
                  "a lazy genius who looks half asleep", "a reckless young cavalryman", "a wild tattooed raider",
                  "a mysterious wanderer with a mask pushed up"],
        "mature": ["a strict honourable general", "a jolly bearded cook", "a cold calculating spymaster",
                   "a shrewd merchant prince"],
        "elder": ["a wise old sage", "a weathered old admiral", "a scarred grim old veteran", "a pious old temple guardian"],
    },
}
# A third set (--set 3) walks new kinds of people, so the hand-picked gallery of the hero setup keeps surprising.
CHARMS3 = {
    "f": {
        "young": ["a cheerful street-food cook with rolled sleeves", "a stern young magistrate with an official cap",
                  "a dreamy stargazer holding a brass astrolabe", "a cocky mercenary captain with a grin",
                  "a quiet archivist with ink-stained fingers", "a bold falconer with a hawk on her glove",
                  "a sharp-witted gambler shuffling cards", "a graceful spear dancer with ribbons",
                  "a fiery blacksmith's apprentice with soot on her cheek", "a calm herb-gatherer with a basket",
                  "a sleepy-eyed alchemist with goggles on her head", "a proud horse-breaker with a riding crop",
                  "a gentle lantern-maker with paper lanterns", "a dashing courier in a travelling cloak",
                  "a solemn oath-keeper knight in light armour", "a laughing pearl diver with wet hair"],
        "mature": ["a formidable guild mistress", "a weary but kind field surgeon",
                   "a cunning tea-house owner", "a battle-hardened siege engineer"],
        "elder": ["a sharp-eyed old cartographer", "a serene old abbess", "a fearsome old pirate queen",
                  "a gentle old storyteller"],
    },
    "m": {
        "young": ["a cheerful wandering musician with a lute", "a serious young engineer with a slide rule",
                  "a dashing highwayman with a feathered hat", "a shy apprentice mage with a glowing charm",
                  "a proud falconer prince", "a grinning river ferryman", "a cool-headed fencing master",
                  "a wild-haired storm caller", "a polite scholar-swordsman", "a broad-shouldered smith with a hammer",
                  "a sly fox-eyed fixer", "a solemn young executioner in black", "a sunny farm boy turned soldier",
                  "a haughty young admiral", "a scarred pit fighter with taped hands", "a quiet bowyer with a longbow"],
        "mature": ["a gruff quartermaster", "a smiling silk merchant", "a weathered border ranger",
                   "a calm court astrologer"],
        "elder": ["a fierce old warlord", "a mild old schoolmaster", "a one-eyed old pirate", "a stately old chancellor"],
    },
}
# A fourth set (--set 4) is one 8x8 sheet of 64 busts per culture, each culture's sheet in one of several art styles
# (walked across the cultures) so the cast does not all look painted by one hand. The peoples' own realms get
# sellswords: the mercenary bands they hire out.
STYLES = [
    ("ink", "East Asian ink-wash painting rendered as pixel art: muted earthy palette of ink black, umber, faded "
            "vermilion and jade, brushy uneven dark outlines, soft paper-toned highlights"),
    ("gothic", "dark-fantasy pixel art: low-key dramatic chiaroscuro, desaturated cool palette with warm ember "
               "highlights, gritty textured clusters, strong rim light"),
    ("cel", "vivid retro console-RPG pixel art: flat bright cel colours, bold black outlines, simple two-tone shading, "
            "crisp and clean"),
    ("storybook", "soft storybook watercolour pixel art: pastel palette, gentle ordered dithering, warm glowing light, "
                  "rounded friendly shapes"),
    ("oil", "classical oil-portrait pixel art: rich deep jewel tones, painterly pixel clusters, warm candle key light "
            "and deep shadow"),
]
PEOPLES = {"barga_clans", "dolme_deephold", "dueok_fireisles", "garam_thrones", "haein_tidecourt", "moraeiri_pack",
           "solbaram_greatwood", "yeoubi_markets"}
SELLSWORDS = {
    "f": {
        "young": ["a sellsword captain with a notched blade over her shoulder", "a crossbow mercenary with a bolt pouch",
                  "a scout for hire with a hooded cloak", "a duelist-for-hire with a rapier and a smirk",
                  "a shield-maiden mercenary with a round shield", "a camp-follower turned spear-fighter",
                  "a knife-thrower with bandoliers", "a mounted lancer for hire with a pennant"],
        "mature": ["a hard-bargaining mercenary paymistress", "a veteran company sergeant with a whistle"],
        "elder": ["an old free-company founder with a battle standard", "a grizzled mercenary drillmaster"],
    },
    "m": {
        "young": ["a sellsword with a two-handed sword", "a halberdier of a free company", "a mercenary archer with a war bow",
                  "a hired axe-man with a scarred grin", "a mercenary outrider with a short bow", "a young recruit in borrowed armour",
                  "a siege sapper for hire with a pick", "a masked bounty hunter"],
        "mature": ["a free-company captain counting coin", "a mercenary standard-bearer"],
        "elder": ["an old warband chief with trophies", "a one-armed veteran mercenary quartermaster"],
    },
}
AGES = {"young": "in their twenties", "mature": "in their late thirties", "elder": "in their sixties"}
# per sex: 24 cells, sixteen young, four mature, four elders, spread over both sheets
AGE_PLAN = ["young", "young", "young", "young", "mature", "elder"] * 4
COLS, ROWS = 6, 4  # a sheet: two rows of women over two rows of men


def cycle(pool: list, i: int, offset: int = 0):
    distinct = list(dict.fromkeys(pool))
    return distinct[(i + offset) % len(distinct)]


def tone(hex_colour: str) -> str:
    """Words for a skin colour: how light it is, and its hue when it is not a human one."""
    r, g, b = (int(hex_colour[i:i + 2], 16) for i in (1, 3, 5))
    lum = 0.3 * r + 0.59 * g + 0.11 * b
    word = ("very fair" if lum > 215 else "fair" if lum > 195 else "light" if lum > 175 else "warm tan" if lum > 150
            else "brown" if lum > 120 else "deep brown")
    if g > r and g >= b:
        word += " green-tinged"
    elif b > r:
        word += " blue-tinged"
    elif max(r, g, b) - min(r, g, b) < 24:
        word += " stone-grey"
    return word


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--content", default="content")
    parser.add_argument("--only", help="one culture key (e.g. cheonwon) for a trial")
    parser.add_argument("--quality", default="low")
    parser.add_argument("--batch", default="bank-2026-11-30")
    parser.add_argument("--set", type=int, default=1, help="1: the first 48 per culture; 2: 48 more, each with its own charm; 3: 48 more new kinds of people; 4: one 8x8 sheet of 64 per culture in a rotating art style")
    args = parser.parse_args()

    faces = json.loads((pathlib.Path(args.content) / "core" / "sprites" / "faces.json").read_text(encoding="utf-8"))
    default = faces["default"]
    busts = json.loads((HERE / "requests" / "busts-2026-11-29.json").read_text(encoding="utf-8"))
    looks = {}
    for item in busts["items"]:
        prompt = item["prompt"]
        looks[item["culture"]] = prompt[prompt.index("All are people of"):prompt.index("Row 1")].strip()

    cols, rows_n, per_sex = (8, 8, 32) if args.set >= 4 else (COLS, ROWS, 24)
    items = []
    for number_of_culture, (culture, style) in enumerate(faces["cultures"].items()):
        key = culture.split("/")[-1]
        if args.only and key != args.only:
            continue
        pick = lambda name: style.get(name, default.get(name))  # noqa: E731
        skins = pick("skins")
        hair_colours = [c for c in pick("hairColours") if c not in ("white", "grey", "silver")] or pick("hairColours")
        cells = []
        for sex, pool_name in (("f", "hairWomen"), ("m", "hairMen")):
            pool = [h for h in pick(pool_name) if h != "bald" or sex == "m"]
            beards = [b for b in (pick("beards") or ["none"])]
            first = 24 * (args.set - 1)
            for i, age in ((first + j, AGE_PLAN[j % len(AGE_PLAN)]) for j in range(per_sex)):
                colour = "white" if age == "elder" else cycle(hair_colours, i, 0 if sex == "f" else 1)
                hair = cycle(pool, i * (args.set * 2 - 1), 0 if sex == "f" else 2)
                skin_index = (i * 3 + (0 if sex == "f" else 1)) % len(skins)
                tags = {"sex": sex, "age": age, "hairColour": colour, "hair": hair, "skin": skins[skin_index]}
                shade = "silver-white" if age == "elder" else COLOUR_WORDS.get(colour, colour)
                who = f"{'a woman' if sex == 'f' else 'a man'} {AGES[age].replace('their', 'her' if sex == 'f' else 'his')}"
                head = HAIR_WORDS.get(hair, hair) if hair == "bald" else f"{shade} hair worn as {HAIR_WORDS.get(hair, hair)}"
                words = f"{who}, {head}, {tone(skins[skin_index])} skin"
                if args.set > 1:
                    if args.set >= 4:
                        band = (SELLSWORDS if key in PEOPLES else {x: {a: CHARMS[x][a] + CHARMS3[x][a] for a in AGES} for x in "fm"})[sex][age]
                    else:
                        band = (CHARMS3 if args.set >= 3 else CHARMS)[sex][age]
                    charm = band[(AGE_PLAN[:i % 24].count(age) + (i - first) // 24 * 3 + len(key)) % len(band)]
                    tags["charm"] = charm
                    words = f"{charm}, {who[2:] if who.startswith('a ') else who}, {head}, {tone(skins[skin_index])} skin"
                if sex == "m":
                    beard = "none" if age == "young" and i % 3 else cycle(beards, i)
                    tags["beard"] = beard
                    words += f", {BEARD_WORDS.get(beard, beard)}"
                cells.append((f"{sex}{i:02d}", tags, words))
        women = [c for c in cells if c[0][0] == "f"]
        men = [c for c in cells if c[0][0] == "m"]
        per = cols * rows_n // 2
        for sheet in range(len(women) // per):
            number = sheet + 1 + 2 * (args.set - 1)
            group = women[sheet * per:(sheet + 1) * per] + men[sheet * per:(sheet + 1) * per]
            rows = [group[r * cols:(r + 1) * cols] for r in range(rows_n)]
            art = STYLES[number_of_culture % len(STYLES)]
            look = (f"Art style for the whole sheet: {art[1]}; still native low-resolution pixel art. " if args.set >= 4 else "")
            prompt = (
                f"Sprite sheet of {cols * rows_n} separate pixel art character busts arranged in a strict grid of {cols} "
                f"columns and {rows_n} rows, one bust centred in each equal cell with empty space between them, fully "
                "transparent background, no backdrop, no frames. Every bust shows one clearly adult person from the head "
                "down to the waist, the head turned about 20 degrees toward the viewer's right in three-quarter view, "
                f"same scale and same light from the upper left. {look}{looks.get(culture, '')} "
                + " ".join(f"Row {r + 1} left to right: " + "; ".join(c[2] for c in row) + "." for r, row in enumerate(rows))
                + " Every one is a very attractive, charming character with real presence: beautiful or handsome anime-"
                "inspired faces, bright expressive eyes with highlights, glossy detailed hair, "
                + ("every bust a clearly different person whose expression, pose and outfit show the personality "
                   "named for them, no two alike," if args.set > 1 else "warm or confident expressions, each with "
                   "their own personality and pose,")
                + " elegant fully clothed fantasy outfits with rich "
                "detail, tasteful and store-safe; elders are dignified and good-looking too. Native low-resolution pixel "
                "art as if each bust were drawn at 64 by 80 pixels and scaled up: big crisp square pixels, one-pixel dark "
                "outline, hue-shifted limited palette, clean pixel clusters, no anti-aliasing, no blur, no text, no "
                "watermark."
            )
            items.append({
                "name": f"bank_{key}_{number}",
                "culture": culture,
                "grid": [cols, rows_n],
                **({"style": art[0]} if args.set >= 4 else {}),
                "cells": [c[0] for c in group],
                "tags": {c[0]: c[1] for c in group},
                "prompt": prompt,
            })

    request = {
        "batch": args.batch,
        "kind": "sheet",
        "params": {"model": "gpt_image_2_6", "quality": args.quality, "resolution": "2k" if args.set >= 4 else "1k",
                   "aspect_ratio": "3:4" if args.set >= 4 else "16:9",
                   "background": "transparent"},
        "items": items,
    }
    out = HERE / "requests" / f"{args.batch}{'-set' + str(args.set) if args.set > 1 else ''}{'-' + args.only if args.only else ''}.json"
    out.write_text(json.dumps(request, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"wrote {out}: {len(items)} sheets")


if __name__ == "__main__":
    main()
