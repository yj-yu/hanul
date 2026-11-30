#!/usr/bin/env python3
"""Draws the human figure parts of the unit sprites at grown-up proportions.

Every body, head, hair style, beard, hat, helmet, cape and mount that sits on a person is drawn here and written as a
text grid into content/<pack>/sprites/parts/ (the legend is in that folder's README). Weapons, shields and hand tools are
hand-drawn grids and are not touched.

Proportions: a person stands about 30 pixels tall on the 40x40 canvas, roughly six heads: the head is five rows with a
one-pixel eye and a nose, the torso eight rows with the hands at the hips, and the legs thirteen rows. Everything is laid
out on a 32x32 design grid (feet on row 30, head top on row 3, chest centred on column 15.5) and moved by (4, 8) onto the
canvas, so a crest or a giant may rise up to eight rows above the design grid.

    python3 tools/spritepaint/figures.py --content content
"""
from __future__ import annotations

import argparse
import os

OX, OY = 4, 8  # design grid -> canvas
CANVAS = 40

# ---------------------------------------------------------------------------------------------------------------------
# Grid helpers


class Grid:
    """A sparse picture in design coordinates: (x, y) -> role character."""

    def __init__(self) -> None:
        self.cells: dict[tuple[int, int], str] = {}

    def set(self, x: int, y: int, c: str) -> None:
        if c == '.':
            return
        self.cells[(x, y)] = c

    def get(self, x: int, y: int) -> str:
        return self.cells.get((x, y), '.')

    def stamp(self, x0: int, y0: int, rows: list[str] | str) -> None:
        """Lays a small grid with its top-left at (x0, y0); '.' keeps what is there, ' ' too."""
        if isinstance(rows, str):
            rows = [r for r in rows.strip('\n').split('\n')]
        for dy, row in enumerate(rows):
            for dx, c in enumerate(row):
                if c not in '. ':
                    self.set(x0 + dx, y0 + dy, c)

    def erase(self, x: int, y: int) -> None:
        self.cells.pop((x, y), None)

    def outline(self, keep_open: set[tuple[int, int]] | None = None) -> None:
        """Rings every filled pixel with outline on its four sides."""
        filled = [p for p, c in self.cells.items() if c != 'k']
        for (x, y) in filled:
            for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if (nx, ny) not in self.cells and not (keep_open and (nx, ny) in keep_open):
                    self.cells[(nx, ny)] = 'k'

    def write(self, path: str, comment: str, extra: list[str] | None = None) -> None:
        xs = [x for x, _ in self.cells]
        ys = [y for _, y in self.cells]
        x0, x1, y0, y1 = min(xs), max(xs), min(ys), max(ys)
        cx, cy = x0 + OX, y0 + OY
        if cx < 0 or cy < 0 or x1 + OX >= CANVAS or y1 + OY >= CANVAS:
            raise SystemExit(f"{path}: part leaves the {CANVAS}x{CANVAS} canvas ({cx},{cy})-({x1 + OX},{y1 + OY})")
        name = os.path.splitext(os.path.basename(path))[0]
        lines = [f"# {name}: sprite part, see content/core/sprites/README.md for the legend",
                 f"# {comment}",
                 "# Drawn by tools/spritepaint/figures.py; edit the generator, not this file."]
        lines += extra or []
        lines.append(f"@offset {cx},{cy}")
        for y in range(y0, y1 + 1):
            lines.append(''.join(self.get(x, y) for x in range(x0, x1 + 1)))
        with open(path, 'w', encoding='utf-8') as f:
            f.write('\n'.join(lines) + '\n')


# ---------------------------------------------------------------------------------------------------------------------
# The body: torso rows 9-16 (belt on 16), arms on columns 11 and 20, hands on row 17, hips 17, legs 18-29, boots 30.

TORSO = {9: (12, 19), 10: (12, 19), 11: (12, 19), 12: (12, 19), 13: (12, 19), 14: (13, 18), 15: (13, 18), 16: (13, 18)}
BACK_ARM, FRONT_ARM = 11, 20
LEG_TOP, LEG_BOTTOM, FEET = 18, 29, 30
BACK_LEG, FRONT_LEG = (13, 14), (16, 17)


def cloth_shade(x: int, y: int, x0: int, x1: int, base='b', shade='B', light='d') -> str:
    if x == x1:
        return shade
    if x == x0 and y <= 11:
        return light
    return base


class Body:
    """Builds one body part from a few choices; the drawing functions below fill in the cloth."""

    def __init__(self, broad: bool = False) -> None:
        self.g = Grid()
        self.broad = broad

    def torso(self, fn) -> None:
        for y, (x0, x1) in TORSO.items():
            if self.broad:
                x0, x1 = x0 - 1, x1 + 1
            for x in range(x0, x1 + 1):
                self.g.set(x, y, fn(x, y, x0, x1))

    def arms(self, back='B', front='b', front_low='B', hands='s', length=17, sleeve_end: str | None = None) -> None:
        ba, fa = (BACK_ARM - 1, FRONT_ARM + 1) if self.broad else (BACK_ARM, FRONT_ARM)
        for y in range(10, length):
            self.g.set(ba, y, back)
            self.g.set(fa, y, front if y < 14 else front_low)
        if sleeve_end:
            self.g.set(ba, length - 1, sleeve_end)
            self.g.set(fa, length - 1, sleeve_end)
        if hands:
            self.g.set(ba, length, 'S')
            self.g.set(fa, length, hands)

    def belt(self, c='c', y=16) -> None:
        x0, x1 = TORSO[y]
        if self.broad:
            x0, x1 = x0 - 1, x1 + 1
        for x in range(x0, x1 + 1):
            self.g.set(x, y, c if x < x1 else c.upper() if c.islower() else c)

    def hips(self, fn=None) -> None:
        for x in range(13, 19):
            self.g.set(x, 17, fn(x) if fn else ('L' if x <= 15 else 'R'))

    def legs(self, top=LEG_TOP, boots=('f', 'F'), bare=False) -> None:
        for y in range(top, LEG_BOTTOM + 1):
            for x in BACK_LEG:
                self.g.set(x, y, 'L')
            for x in FRONT_LEG:
                self.g.set(x, y, 'R')
        if top > LEG_TOP:
            return
        # The crotch closes the gap at the top of the legs.
        self.g.set(15, LEG_TOP, 'L')

    def feet(self, back='f', front='F', top: int = 28) -> None:
        # Boots: shafts from `top`, then the foot with its toe forward (to the right).
        for y in range(top, FEET):
            for x in BACK_LEG:
                self.g.set(x, y, back)
            for x in FRONT_LEG:
                self.g.set(x, y, front)
        for x in (13, 14, 15):
            self.g.set(x, FEET, back)
        for x in (16, 17, 18):
            self.g.set(x, FEET, front)

    def skirt(self, hem: int, fn, flare: int = 0) -> None:
        """A skirt, robe or tassets from the hips down to `hem`, flaring `flare` pixels each side towards the hem."""
        for y in range(17, hem + 1):
            t = (y - 17) / max(1, hem - 17)
            grow = round(flare * t)
            x0, x1 = 13 - grow, 18 + grow
            for x in range(x0, x1 + 1):
                self.g.set(x, y, fn(x, y, x0, x1))
            # Clear any leg pixels the skirt overlaps (legs are drawn first only below the hem).

    def done(self) -> Grid:
        self.g.outline()
        return self.g


def standard_lower(b: Body, hem_fn=None, hem=17, boots=('f', 'F'), boot_top=27, flare=0, legs_top=None) -> None:
    """Trousers and boots under whatever hangs from the hips."""
    top = max(LEG_TOP, hem + 1) if legs_top is None else legs_top
    b.legs(top=top)
    b.feet(*boots, top=max(boot_top, top))
    if hem_fn:
        b.skirt(hem, hem_fn, flare)
    else:
        b.hips()


# Patterns ------------------------------------------------------------------------------------------------------------

def p_cloth(base='b', shade='B', light='d'):
    return lambda x, y, x0, x1: cloth_shade(x, y, x0, x1, base, shade, light)


def p_lamellar(a='b', b='B', lace='m'):
    def f(x, y, x0, x1):
        if y == 9:
            return lace
        if x == x1:
            return b
        return a if (x + (y // 2)) % 2 == 0 else b
    return f


def p_mail(a='m', b='M'):
    def f(x, y, x0, x1):
        if x == x1:
            return b
        return a if (x + y) % 2 == 0 else b
    return f


def p_scale(a='m', b='M'):
    def f(x, y, x0, x1):
        if x == x1:
            return b
        return b if (y % 2 == 0 and x % 2 == 0) or (y % 2 == 1 and x % 2 == 1 and y > 10) else a
    return f


def p_skirt(base='b', shade='B', light='d', pleats=False, hem_c=None, hem=99):
    def f(x, y, x0, x1):
        if hem_c and y == hem:
            return hem_c
        if x == x1 or x == x0:
            return shade
        if pleats and (x - x0) % 2 == 1 and y > 18:
            return shade
        if x == x0 + 1 and y < 20:
            return light
        return base
    return f


# ---------------------------------------------------------------------------------------------------------------------
# Bodies

BODIES: dict[str, tuple[str, callable]] = {}


def body(name: str, comment: str):
    def wrap(fn):
        BODIES[name] = (comment, fn)
        return fn
    return wrap


@body('cloth', 'Plain tunic with a dyed belt over trousers and boots.')
def _cloth():
    b = Body()
    b.torso(p_cloth())
    b.arms()
    b.belt('C')
    standard_lower(b, hem_fn=p_skirt(), hem=18)
    return b.done()


@body('light_armor', 'Padded jacket with an accent collar and shoulder trim, a belt with a buckle, a short skirt.')
def _light_armor():
    b = Body()

    def f(x, y, x0, x1):
        if y == 9 and x in (12, 13, 18, 19):
            return 'c'
        if y == 10 and x in (15, 16):
            return 'c'
        if y in (12, 14) and x < x1:
            return 'B'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(front='b', back='B', sleeve_end='c')
    b.belt('h')
    standard_lower(b, hem_fn=p_skirt('b', 'B', 'd', pleats=True), hem=20)
    return b.done()


@body('brigandine', 'Studded brigandine in the accent colour over a mail skirt, steel shoulders, a coloured belt.')
def _brigandine():
    b = Body()

    def f(x, y, x0, x1):
        if y == 9:
            return 'm' if x in (12, 13, 18, 19) else 'c'
        if x == x1:
            return 'C'
        if (y in (11, 14)) and x % 2 == 0:
            return 'm'
        return 'c'
    b.torso(f)
    b.arms(back='M', front='m', front_low='M')
    b.belt('h')
    standard_lower(b, hem_fn=p_mail(), hem=20)
    return b.done()


@body('lamellar', 'Laced lamellar coat in the culture colour, steel shoulder lames and a long lamellar skirt.')
def _lamellar():
    b = Body()
    b.torso(p_lamellar())
    b.arms(back='M', front='m', front_low='B')
    b.belt('h')
    standard_lower(b, hem_fn=p_lamellar('b', 'B', 'B'), hem=22)
    return b.done()


@body('hanmoe_traveller', 'Hanmoe commander: layered mountain coat with a pale crossed collar and split skirt.')
def _hanmoe_traveller():
    b = Body()
    b.torso(lambda x, y, x0, x1: 'H' if x >= x1 - 1 else 'b' if x < x0 + 2 else 'h')
    b.arms(back='H', front='b', front_low='B', sleeve_end='l')
    b.belt('C')
    standard_lower(b, hem_fn=p_skirt('h', 'H', 'b', pleats=True), hem=23, flare=2)
    # Two lapped panels, a linen collar, and a brooch above the sash.
    b.g.stamp(11, 8, """
..HB....dB.
.HddB..dBB.
..Bll.ddB..
...Bllb....
.dd..ll....
.B...mdb...
..ccC..b...
...cCclBB..
""")
    b.g.stamp(12, 17, """
.cclccccc.
..dB.Hbb..
.dbB.Hbb..
.db..HbB..
dbB..HHbd.
dbH..HHbd.
.HH...Bd..
""")
    for y in range(20, 24):
        b.g.erase(15, y)
    return b.done()


@body('stone_mail', 'Dense iron scales over a slate tunic, a copper belt and heavy boots.')
def _stone_mail():
    b = Body(broad=True)
    b.torso(p_scale('m', 'M'))
    b.arms(back='M', front='m', front_low='M')
    b.belt('c')
    standard_lower(b, hem_fn=p_scale('m', 'M'), hem=20, boot_top=26)
    return b.done()


@body('eldmark_mail', 'Mail hauberk under a surcoat with a gold cross on the chest, mail sleeves, a belt at the hips.')
def _eldmark_mail():
    b = Body()

    def f(x, y, x0, x1):
        if y == 9 and x in (12, 19):
            return 'm'
        if x == 16 and 10 <= y <= 15 or (y == 12 and 15 <= x <= 17):
            return 'c'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='M', front='m', front_low='M')
    b.belt('C')

    def skirt(x, y, x0, x1):
        if y >= 21:
            return p_mail()(x, y, x0, x1)
        return 'B' if x in (x0, x1) else 'b'
    standard_lower(b, hem_fn=skirt, hem=22)
    return b.done()


@body('eldmark_plate', 'Plate harness with round pauldrons; a narrow surcoat with the gold cross runs down the breastplate.')
def _eldmark_plate():
    b = Body()

    def f(x, y, x0, x1):
        if x in (15, 16) and y >= 10:
            if x == 16 and 10 <= y <= 15 or (y == 12):
                return 'c'
            return 'b'
        if x == x1 or y == 16:
            return 'M'
        if x == x0 + 1 and y <= 12:
            return 'l'
        return 'm'
    b.torso(f)
    b.arms(back='M', front='m', front_low='M', hands='M')
    b.g.stamp(11, 9, ['m'])
    b.g.stamp(19, 9, ['mm'])
    b.g.stamp(20, 10, ['m'])

    def tassets(x, y, x0, x1):
        return 'M' if x in (x0, x1) or y == 20 else 'm'
    b.legs(top=21)
    for y in range(21, 28):
        b.g.set(13, y, 'm' if y % 3 else 'M')
        b.g.set(14, y, 'M')
        b.g.set(16, y, 'm' if y % 3 else 'M')
        b.g.set(17, y, 'M')
    b.g.set(15, 21, 'M')
    b.feet('M', 'm', top=28)
    b.skirt(20, tassets)
    return b.done()


@body('karamsar_mail', 'Mail hauberk under a lapis tabard with a star glint and a turquoise belt; the mail shows at the hem.')
def _karamsar_mail():
    b = Body()

    def f(x, y, x0, x1):
        if y <= 10 or x in (x0, x1):
            return 'm' if (x + y) % 2 else 'M'
        if (x, y) == (16, 12):
            return 'l'
        return 'H' if x == x1 - 1 else 'h'
    b.torso(f)
    b.arms(back='M', front='m', front_low='M')
    b.belt('c')

    def skirt(x, y, x0, x1):
        if y >= 21:
            return 'm' if (x + y) % 2 else 'M'
        return 'H' if x in (x0, x1) else 'h'
    standard_lower(b, hem_fn=skirt, hem=22)
    return b.done()


@body('karamsar_robe', 'Flowing desert robe with a turquoise sash, reaching below the knees over soft boots.')
def _karamsar_robe():
    b = Body()

    def f(x, y, x0, x1):
        if y == 12:
            return 'c' if x < x1 else 'C'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='B', front='b', front_low='b', sleeve_end='B')
    b.belt('c')
    standard_lower(b, hem_fn=p_skirt('b', 'B', 'd', hem_c='B', hem=25), hem=25, flare=1)
    return b.done()


@body('jargai_deel', 'Long riding coat crossed over the chest with a light lapel and a red sash, split for the saddle.')
def _jargai_deel():
    b = Body()

    def f(x, y, x0, x1):
        if (x, y) in ((14, 9), (15, 10), (16, 11), (17, 12), (18, 13), (13, 9)):
            return 'l'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='B', front='b', front_low='b', sleeve_end='l')
    b.belt('c')

    def skirt(x, y, x0, x1):
        if x == 16 and y > 19:
            return 'k'
        if y == 24:
            return 'l'
        return 'B' if x in (x0, x1) else 'b'
    standard_lower(b, hem_fn=skirt, hem=24, flare=1, boot_top=24)
    return b.done()


@body('amanagi_do', 'Lacquered cuirass with laced shoulder plates (sode) and hanging tassets over wide trousers.')
def _amanagi_do():
    b = Body()

    def f(x, y, x0, x1):
        if y in (13, 15) and x < x1:
            return 'c'
        if x == x1:
            return 'B'
        if x == x0 + 1 and y < 12:
            return 'd'
        return 'b'
    b.torso(f)
    b.arms(back='B', front='h', front_low='H')
    # Sode: square plates over the shoulders.
    b.g.stamp(10, 9, ['bb', 'Bc', 'bB', 'cB'])
    b.g.stamp(20, 9, ['bb', 'bc', 'Bb', 'cB'])
    b.belt('h')

    def tassets(x, y, x0, x1):
        if x == 16:
            return 'k'
        if y == 19:
            return 'c'
        return 'B' if x in (x0, x1) else 'b'
    standard_lower(b, hem_fn=tassets, hem=21, flare=1)
    return b.done()


@body('mahadipa_cloth', 'Bare-shouldered levy in a white dhoti with a teal sash across the chest.')
def _mahadipa_cloth():
    b = Body()

    def f(x, y, x0, x1):
        if x - 12 == y - 9 or x - 13 == y - 9:
            return 'c'
        return 'S' if x == x1 else 's'
    b.torso(f)
    b.arms(back='S', front='s', front_low='S', hands='s')
    b.belt('b')

    def dhoti(x, y, x0, x1):
        if y == 17 and x == 15:
            return 'U'
        return 'U' if x in (x0, x1) else 'l'
    b.legs(top=23)
    for y in range(23, 28):
        for x in BACK_LEG:
            b.g.set(x, y, 'S')
        for x in FRONT_LEG:
            b.g.set(x, y, 's')
    b.feet('W', 'w', top=29)
    b.skirt(22, dhoti, flare=1)
    return b.done()


@body('mahadipa_kavach', "Quilted saffron armour with bronze plates sewn in rows, a teal belt and a short skirt: the king's guard.")
def _mahadipa_kavach():
    b = Body()

    def f(x, y, x0, x1):
        if y % 2 == 0 and x % 2 == 1 and x < x1:
            return 'm'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='B', front='b', front_low='m', hands='s')
    b.belt('c')
    standard_lower(b, hem_fn=p_skirt('b', 'B', 'd', pleats=True, hem_c='d', hem=21), hem=21, flare=1)
    return b.done()


@body('scale_skin', 'Garam: a scaled bare chest in the people\'s own hide, a reed sash and a reed skirt.')
def _scale_skin():
    b = Body()

    def f(x, y, x0, x1):
        if x == x1:
            return 'S'
        if (x + y) % 3 == 0:
            return 'h'
        return 's'
    b.torso(f)
    b.arms(back='S', front='s', front_low='S')
    b.belt('c')

    def reed(x, y, x0, x1):
        return 'W' if (x + (y // 2)) % 2 else 'w'
    b.legs(top=22)
    for y in range(22, 30):
        for x in BACK_LEG:
            b.g.set(x, y, 'S')
        for x in FRONT_LEG:
            b.g.set(x, y, 's')
    b.feet('S', 's', top=30)
    b.skirt(21, reed, flare=1)
    return b.done()


@body('reed_wrap', 'Garam: scaled shoulders over a reed skirt.')
def _reed_wrap():
    b = Body()

    def f(x, y, x0, x1):
        if y <= 10:
            return 'h' if x % 2 else 'H'
        if x == x1:
            return 'S'
        return 's'
    b.torso(f)
    b.arms(back='H', front='h', front_low='s')
    b.belt('w')

    def reed(x, y, x0, x1):
        return 'W' if (x + (y // 2)) % 2 else 'w'
    b.legs(top=23)
    for y in range(23, 30):
        for x in BACK_LEG:
            b.g.set(x, y, 'S')
        for x in FRONT_LEG:
            b.g.set(x, y, 's')
    b.feet('S', 's', top=30)
    b.skirt(22, reed, flare=1)
    return b.done()


@body('fox_robe', 'Yeoubi: a russet robe with a white collar, wide sleeves, and a bushy white-tipped tail behind.')
def _fox_robe():
    b = Body()

    def f(x, y, x0, x1):
        if y == 9 or (y == 10 and x in (14, 15)):
            return 'l'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='B', front='b', front_low='b', sleeve_end='l')
    b.belt('h')
    # Tail: from the small of the back, sweeping out and down to the left.
    b.g.stamp(6, 15, [
        '...ccC',
        '.cccCC',
        'cccCC.',
        'lcccC.',
        'llcC..',
        '.ll...',
    ])
    standard_lower(b, hem_fn=p_skirt('b', 'B', 'd', hem_c='l', hem=25), hem=25, flare=1)
    return b.done()


@body('hide_wrap', 'Dueok: broad bare shoulders and arms, a hide wrap over one shoulder and a red belt.')
def _hide_wrap():
    b = Body(broad=True)

    def f(x, y, x0, x1):
        if 14 <= x <= 17 + (y - 9) // 3 and y >= 10 + (17 - x) // 2:
            return 'B' if x == x1 or (x + y) % 4 == 0 else 'b'
        return 'S' if x == x1 else 's'
    b.torso(f)
    b.arms(back='S', front='s', front_low='s')
    b.belt('C')

    def hide(x, y, x0, x1):
        if y == 20 and x % 2:
            return '.'
        return 'B' if x in (x0, x1) else 'b'
    b.legs(top=21)
    for y in range(21, 30):
        for x in BACK_LEG:
            b.g.set(x, y, 'S')
        for x in FRONT_LEG:
            b.g.set(x, y, 's')
    b.feet('S', 's', top=30)
    b.skirt(20, hide, flare=1)
    return b.done()


@body('bark_cloak', 'Solbaram: a green bark-dyed cloak over a leather jerkin, the hem cut like leaves.')
def _bark_cloak():
    b = Body()

    def f(x, y, x0, x1):
        if x <= 14 and y >= 10:
            return 'B'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='B', front='w', front_low='w')
    b.belt('W')
    # Cloak falling behind the back to the knees, with a leafy hem.
    for y in range(10, 25):
        b.g.set(10, y, 'B')
        b.g.set(11, y, 'b' if y > 16 else 'B')
    b.g.stamp(9, 21, ['.B', 'BB', 'hB', '.h'])

    def leaf(x, y, x0, x1):
        if y == 21:
            return 'h' if x % 2 else 'H'
        return 'B' if x in (x0, x1) else 'b'
    standard_lower(b, hem_fn=leaf, hem=21)
    return b.done()


@body('sand_wrap', 'Moraeiri: a pale desert wrap over sand-coloured cloth, fur at the arms.')
def _sand_wrap():
    b = Body()

    def f(x, y, x0, x1):
        if y <= 10 or (x - 12 == 14 - y + 9):
            return 'l'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='B', front='b', front_low='h', sleeve_end='h')
    b.belt('h')
    standard_lower(b, hem_fn=p_skirt('b', 'B', 'l', hem_c='l', hem=22), hem=22, flare=1)
    return b.done()


@body('giant_hide', 'Barga: a giant a head taller and far broader than a man, in a hide wrap with a bone belt; pair with giant_head.')
def _giant_hide():
    g = Grid()
    # Design rows: head on -3..2 (giant_head), torso 3-15, legs 18-29, feet 30.
    for y in range(3, 16):
        w = 6 if y < 12 else 5
        for x in range(15 - w, 17 + w):
            c = 's'
            if x >= 16 + w:
                c = 'S'
            if 13 <= x <= 18 and y >= 5 + (18 - x) // 2 and y < 12:
                c = 'b' if (x + y) % 3 else 'B'
            g.set(x, y, c)
    # Arms hanging like trunks.
    for y in range(4, 17):
        for x in (7, 8):
            g.set(x, y, 'S')
        for x in (23, 24):
            g.set(x, y, 's' if y < 12 else 'S')
    for x in (7, 8):
        g.set(x, 17, 'S')
    for x in (23, 24):
        g.set(x, 17, 's')
    for x in range(10, 22):
        g.set(x, 15, 'l' if x % 3 == 0 else 'u')
    for y in range(16, 21):
        for x in range(10, 22):
            if y == 20 and x % 2:
                continue
            g.set(x, y, 'B' if x in (10, 21) else 'b')
    for y in range(21, 30):
        for x in (11, 12, 13):
            g.set(x, y, 'L')
        for x in (17, 18, 19):
            g.set(x, y, 'R')
    for x in (11, 12, 13, 14):
        g.set(x, 30, 'S')
    for x in (17, 18, 19, 20):
        g.set(x, 30, 's')
    g.outline()
    return g


# Townsfolk bodies --------------------------------------------------------------------------------------------------

@body('farmer_wrap', 'Undyed linen jacket with a crossed collar and a knotted rope belt, dyed trousers rolled at the shins.')
def _farmer_wrap():
    b = Body()

    def f(x, y, x0, x1):
        if (x, y) in ((14, 10), (15, 11), (16, 12), (17, 13)):
            return 'U'
        return 'U' if x == x1 else 'u'
    b.torso(f)
    b.arms(back='U', front='u', front_low='u', length=15)
    b.g.set(BACK_ARM, 15, 'S')
    b.g.set(BACK_ARM, 16, 'S')
    b.g.set(FRONT_ARM, 15, 's')
    b.g.set(FRONT_ARM, 16, 's')
    b.belt('w')

    def hem(x, y, x0, x1):
        return 'U' if x == x1 else 'u'
    b.legs()
    b.feet('W', 'w', top=27)
    for x in BACK_LEG:
        b.g.set(x, 26, 'u')
    for x in FRONT_LEG:
        b.g.set(x, 26, 'u')
    b.skirt(18, hem)
    return b.done()


@body('long_skirt', 'Short jacket with a ribbon tie over a full pleated skirt that flares to the feet.')
def _long_skirt():
    b = Body()

    def f(x, y, x0, x1):
        if y >= 13:
            return 'c' if x < x1 else 'C'
        if (x, y) in ((16, 11), (16, 12)):
            return 'h'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='B', front='b', front_low='b', length=16)
    b.g.set(BACK_ARM, 16, 'S')
    b.g.set(FRONT_ARM, 16, 's')
    b.g.erase(BACK_ARM, 17)
    b.g.erase(FRONT_ARM, 17)
    b.legs(top=29)
    b.feet('W', 'w', top=30)

    def skirt(x, y, x0, x1):
        if y == 28:
            return 'C'
        if x in (x0, x1):
            return 'C'
        return 'C' if (x - x0) % 3 == 2 and y > 19 else 'c'
    b.skirt(28, skirt, flare=2)
    return b.done()


@body('apron_coat', 'A dyed coat under a linen work apron with a bib and a pocket.')
def _apron_coat():
    b = Body()

    def f(x, y, x0, x1):
        if 14 <= x <= 17 and y >= 11:
            return 'U' if x == 17 else 'u'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms()
    b.belt('w')

    def apron(x, y, x0, x1):
        if 14 <= x <= 17:
            return 'U' if x == 17 or (y == 19 and x in (15, 16)) else 'u'
        return 'B' if x in (x0, x1) else 'b'
    standard_lower(b, hem_fn=apron, hem=23)
    return b.done()


@body('scholar_robe', 'Long robe with a light crossed collar, wide sleeves hanging past the hands, a sash with a tie.')
def _scholar_robe():
    b = Body()

    def f(x, y, x0, x1):
        if (x, y) in ((14, 9), (14, 10), (15, 11), (16, 12), (17, 13), (13, 9)):
            return 'l'
        return cloth_shade(x, y, x0, x1)
    b.torso(f)
    b.arms(back='B', front='b', front_low='b', hands='', length=18)
    b.g.set(FRONT_ARM + 1, 16, 'B')
    b.g.set(FRONT_ARM + 1, 17, 'B')
    b.g.set(BACK_ARM - 1, 16, 'B')
    b.belt('h')
    b.legs(top=29)
    b.feet('W', 'w', top=29)

    def robe(x, y, x0, x1):
        if x == 15 and 17 <= y <= 20:
            return 'H'
        if y == 28:
            return 'B'
        return 'B' if x in (x0, x1) else 'd' if x == x0 + 1 else 'b'
    b.skirt(28, robe, flare=1)
    return b.done()


@body('monk_robe', 'Plain grey-linen robe with a dyed stole from the right shoulder down across the chest.')
def _monk_robe():
    b = Body()

    def f(x, y, x0, x1):
        if x == 19 - (y - 9) // 1 or x == 18 - (y - 9):
            return 'c' if x < x1 else 'C'
        return 'U' if x == x1 else 'u'
    b.torso(f)
    b.arms(back='U', front='u', front_low='u', length=17)
    b.belt('U')
    b.legs(top=29)
    b.feet('W', 'w', top=29)

    def robe(x, y, x0, x1):
        if y == 28:
            return 'U'
        return 'U' if x in (x0, x1) else 'u'
    b.skirt(28, robe, flare=1)
    return b.done()


# ---------------------------------------------------------------------------------------------------------------------
# Heads. The human head: rows 3-8 (outline on 3, eye on row 5, nose on column 18, neck on 8), columns 13-19.

HEAD = """
.kkkk.
kssssk.
ksseSsk
kSsssk.
.kSsk..
.kSsk..
"""

HEADS = {
    'head': ('A grown face turned to the right: one eye, a nose, a jaw and a neck.', 13, 3, HEAD),
    'hanmoe_traveller_head': ('Hanmoe commander with a 12 by 10 compact head and a three-quarter gaze.', 10, 0, """
....kkkkk...
...knnNnnk..
..knnNNnnnk.
.knnNNnsssk.
.knnSssnsnk.
knnSsEesesk.
.knSsssssssk
..kSSsspsSk.
...kSSssSk..
....kSSk....
"""),
    'fox_head': ('Yeoubi: a fox face with a long pale muzzle and a black nose; ears come from fox_ears.', 13, 3, """
.kkkk...
kssssk..
ksseSlk.
kSslllllk
.kSllkk..
.kSsk....
"""),
    'jackal_head': ('Moraeiri: a jackal face with a long dark muzzle; ears come from jackal_ears.', 13, 3, """
.kkkk...
kssssk..
ksseSSk.
kSsssssSk
.kSSkkkk.
.kSsk....
"""),
    'dueok_head': ('Dueok: a broad horned ogre face with a heavy brow and tusks.', 12, 1, """
.k.....k.
klk...klk.
.kkkkkkk..
.kSSSSSSk.
.ksssseSsk
.kSssssssk
.ksslslsk.
..kSSSSk..
...kSsk...
"""),
    'giant_head': ('Barga: a giant\'s heavy head set low on wide shoulders; the mane comes from giant_mane.', 12, -4, """
..kkkkkk..
.kssssssk.
ksssssesSk
kSssssssk.
kSSssssSk.
.kSSSSSk..
..kSssk...
"""),
}


def head_part(name: str):
    comment, x0, y0, rows = HEADS[name]
    g = Grid()
    g.stamp(x0, y0, rows)
    return comment, g


# ---------------------------------------------------------------------------------------------------------------------
# Headwear: hair, beards, hats and helmets. Each is stamped with its top-left at (x, y) on the design grid. The head
# sits on columns 13-19 and rows 3-8, its top outline on row 3 and the eye at (16, 5).

HEADWEAR: dict[str, tuple[str, int, int, str]] = {
    'bare': ('No hat and no hair: a shaven head.', 14, 3, "kkkk"),
    # Hair ------------------------------------------------------------------------------------------------------------
    'hair_short': ('Short hair with a fringe.', 12, 2, """
.kkkkk.
knnNnnk
knnnnk.
knk....
"""),
    'hair_crop': ('Close-cropped hair.', 13, 2, """
.kkkk.
knNnnk
kn....
"""),
    'hair_topknot': ('Hair drawn up into a topknot on the crown.', 12, 0, """
...kk..
..knnk.
.kkkkkk
knnNnnk
knnnnk.
knk....
"""),
    'hair_spiky': ('Spiky, unruly hair.', 11, 0, """
...k.k..
..knknk.
.kknNnnk
knnnnnnk
.knnnnk.
.knk....
"""),
    'hair_side_part': ('Hair parted on one side and swept to the right over the brow.', 12, 2, """
.kkkkkk.
knnnNNnk
knnnnnk.
knk.....
"""),
    'hair_steppe': ('Shaved crown with a long braid falling behind.', 11, 2, """
..kkkkk
.kSnNnk
.knk...
kn.....
kn.....
kn.....
.kn....
.kn....
..k....
"""),
    'hair_tied': ('Long hair swept back and tied low at the nape.', 11, 2, """
..kkkkk.
.knnNnnk
.knnnnk.
knnk....
knnk....
.knk....
.kck....
.knk....
..k.....
"""),
    'hair_long': ('Long straight hair falling past the shoulders.', 11, 2, """
..kkkkk.
.knnNnnk
knnnnnk.
knnk....
knnk....
knnk....
knnk....
knnk....
.knk....
..k.....
"""),
    'hair_hime': ('Straight bangs and long straight hair cut level.', 11, 2, """
..kkkkk.
.knnNnnk
knnnnnnk
knnk..k.
knnk....
knnk....
knnk....
knnk....
kkkk....
"""),
    'hair_bob': ('Hair cut level at the jaw.', 11, 2, """
..kkkkk.
.knnNnnk
knnnnnk.
knnk....
knnk....
.kkk....
"""),
    'hair_ponytail': ('A high ponytail swinging behind.', 10, 1, """
..kk.....
.knnkkkk.
knnknNnnk
kn.knnnnk
kn.knk...
kn.......
.k.......
"""),
    'hair_twin_buns': ('Hair pinned up in two buns.', 11, 0, """
.kk...kk.
knnkkknnk
.kknNnnk.
.knnnnk..
.knk.....
"""),
    'hair_braids': ('Two braids hanging down the back.', 11, 2, """
..kkkkk.
.knnNnnk
.knnnnk.
knnk....
kn......
knk.....
kn......
knk.....
.k......
"""),
    'hair_curly': ('Thick curly hair.', 11, 1, """
..k.k.k.
.knknknk
knnNnnnk
knnnnnk.
knnk....
.kk.....
"""),
    'hair_wolf': ('Shaggy hair, long at the back.', 11, 1, """
..kkkk..
.knnnnkk
knnNnnnk
knnnnnk.
knnk....
knnk....
.knk....
"""),
    'hair_bun': ('Hair gathered into a bun at the back with a pin.', 10, 1, """
.kkk.....
knnnkkkk.
knnnnNnk.
.kknnnk..
..knk....
"""),
    'hair_twintails': ('Two long tails tied high on each side.', 10, 1, """
.k.kkkk.k
knknNnnkn
knknnnkkn
kn.knk..k
kn.......
kn.......
.k.......
"""),
    'hair_elder': ('White hair pinned in a knot, with a long white beard.', 12, 0, """
...kk...
..kggk..
.kkkkkk.
kggggggk
kgggggk.
kgk.....
....kgk.
...kggk.
....kgk.
.....k..
"""),
    'hair_band': ('Short hair under a cloth headband tied at the back.', 11, 2, """
..kkkkk.
.knnNnnk
kuuuuuuk
kukk....
.k......
"""),
    # Beards (laid over a bare head on the commanders' sheets) ----------------------------------------------------------
    'beard_full': ('A full beard along the jaw.', 13, 5, """
k....kk
knnnnnk
.knnnk.
..kk...
"""),
    'beard_moustache': ('A drooping moustache.', 16, 6, """
.kk
knn
k.k
"""),
    'beard_goatee': ('A small pointed beard on the chin.', 15, 6, """
.kkk
.knk
..k.
"""),
    'beard_long': ('A long beard reaching the chest.', 13, 5, """
k....kk
knnnnnk
.knnnk.
.knnk..
..knk..
...k...
"""),
    'beard_chops': ('Thick side whiskers.', 13, 4, """
kk....
knk...
knnk..
.kk...
"""),
    'beard_braided': ('A beard bound into a braid.', 13, 5, """
k....kk
knnnnnk
.knnnk.
..kck..
..knk..
...k...
"""),
    # Townsfolk hats -----------------------------------------------------------------------------------------------------
    'straw_hat': ('A wide conical straw hat.', 10, 0, """
.....kk....
....kyyk...
...kyyyyk..
.kkyyYyyykk
kYYYYYYYYYYk
.kkkkkkkkkk.
"""),
    'headscarf': ('A cloth headscarf tied under the knot at the back.', 11, 2, """
..kkkkk.
.kcccCck
kccccck.
kcCk....
.kk.....
"""),
    'merchant_cap': ('A soft round merchant\'s cap.', 12, 1, """
..kkkk.
.kccCck
kcccccck
kkkkkkk.
"""),
    'tall_brim_hat': ('A tall black horsehair hat with a wide brim and a chin string.', 10, -1, """
....kkkk...
....keek...
....keek...
.kkkkeekkkk
keeeeeeeeeek
.kkkkkkkkkk.
.....k.....
......k....
"""),
    # Helmets and soldiers' hats ---------------------------------------------------------------------------------------
    'cheonwon_helm': ('Round iron helmet with a red plume and a lamellar neck guard.', 11, -1, """
....kk..
...kcck.
...kck..
..kmmmk.
.kmmlmmk
kmmmmmmk
khhhhhhk
kBk.....
kBk.....
"""),
    'cheonwon_helm_v2': ('File leader\'s helmet: a taller plume and a brow band.', 11, -2, """
...kk...
..kcck..
...kcck.
...kck..
..kmmmk.
.kmmlmmk
kmmmmmmk
khchchhk
kBk.....
kBk.....
"""),
    'cheonwon_cap': ('A soft black official\'s cap with side wings.', 11, 1, """
...kkk...
..keeek..
.keeeeek.
kkeeeeekk
.k......
"""),
    'hanmoe_helm': ('Hanmoe iron helmet with a wide brim and a short spike.', 10, 0, """
.....k....
....kmk...
...kmmmk..
..kmmlmmk.
.kMMMMMMMk
..kBk.....
..kBk.....
"""),
    'hanmoe_helm_v2': ('Hanmoe helmet with a red tassel on the spike.', 10, -1, """
....kck...
....kck...
....kmk...
...kmmmk..
..kmmlmmk.
.kMMMMMMMk
..kBk.....
..kBk.....
"""),
    'hanmoe_archer_helm': ('Hanmoe archer\'s padded cap with ear flaps.', 11, 1, """
..kkkkk.
.kbbdbbk
kbbbbbbk
kBkkkkk.
kBk.....
.k......
"""),
    'hanmoe_cap': ('A felt cap with a turned brim.', 11, 1, """
..kkkk..
.kbbdbk.
kbbbbbbk
kkkkkkk.
"""),
    'hanmoe_hood': ('A dark hood drawn over the head and down to the shoulders.', 11, 1, """
..kkkkk.
.kbbbbbk
kbbbbBbk
kbbk..k.
kbbk....
kbbk....
kBBk....
.kk.....
"""),
    'jingasa': ('Conical lacquered war hat.', 10, 0, """
.....kk....
....kbbk...
...kbcbbk..
..kbbbbbbk.
kkbbbbbbbbkk
kBBBBBBBBBBk
.kkkkkkkkkk.
"""),
    'jingasa_v2': ('Conical war hat with a crest painted on the front.', 10, 0, """
.....kk....
....kbbk...
...kbcbbk..
..kbbbclbk.
kkbbbbccbbkk
kBBBBBBBBBBk
.kkkkkkkkkk.
"""),
    'kabuto': ('Lacquered helmet with a flared neck guard.', 10, 0, """
....kkkk..
...kbbdbk.
..kbbbbbbk
.kmmmmmmmk
kBBkk.....
kBBk......
.kk.......
"""),
    'kabuto_v2': ('Helmet with a short front crest.', 10, -1, """
......kk..
.....kck..
...kkkkk..
..kbbdbbk.
.kbbbbbbbk
.kmmmmmmmk
kBBkk.....
kBBk......
.kk.......
"""),
    'kabuto_general': ('A general\'s helmet with tall golden horns and a wide neck guard.', 9, -4, """
.kk......kk.
.kck....kck.
..kck..kck..
...kcckcck..
....kkkkkk..
....kbbdbbk.
...kbbbbbbbk
...kmmmmmmmk
..kBBBkk....
..kBBk......
...kk.......
"""),
    'kirita_general': ('A tall golden crown worn over the hair.', 11, -3, """
...kk...
..kcck..
.kclcck.
kccccccck
kCcCcCcCk
knnnnnnk.
knk......
"""),
    'general_helm': ('A gilded general\'s helmet with a red plume.', 11, -3, """
.....kk.
....kcck
...kcck.
...kkk..
..kcccck
.kcclcck
kmmmmmmk
khhhhhhk
kBk.....
kBk.....
"""),
    'horn_helm': ('Helmet of horn and leather with two short horns.', 10, 0, """
.kk....kk.
.kwk..kwk.
..kkkkkk..
.kbbdbbbk.
kmmmmmmmk.
kBk.......
.k........
"""),
    'horn_helm_v2': ('Horned helmet with longer curved horns.', 9, -1, """
kk......kk.
kwk....kwk.
.kwk..kwk..
..kkkkkkk..
..kbbdbbbk.
.kmmmmmmmk.
.kBk.......
..k........
"""),
    'jargai_helm': ('Steppe helmet: a pointed iron bowl with fur trim and a long neck flap.', 11, -1, """
....k...
...kmk..
..kmlmk.
.kmmmmmk
kggggggk
kBk.....
kBk.....
kBk.....
.k......
"""),
    'jargai_helm_v2': ('Steppe helmet with a horsehair tassel at the top.', 11, -2, """
...kck..
...kck..
...kmk..
..kmlmk.
.kmmmmmk
kggggggk
kBk.....
kBk.....
kBk.....
.k......
"""),
    'fur_hat': ('A round fur hat with a coloured crown and ear flaps.', 11, 0, """
...kk...
..kcck..
.kggggk.
kggggggk
kgkkkkk.
kgk.....
.k......
"""),
    'nasal_helm': ('Conical helmet with a nose guard.', 12, 0, """
...kk..
..kmlk.
.kmmmmk
kmmmmmMk
kMkkkmk.
.....mk.
"""),
    'nasal_helm_v2': ('Conical helmet with a painted band and a nose guard.', 12, 0, """
...kk..
..kmlk.
.kmmmmk
kcccccCk
kMkkkmk.
.....mk.
"""),
    'great_helm': ('A flat-topped great helm closed over the face with an eye slit.', 12, 1, """
.kkkkkk.
kmmlmmmk
kmmmmmmk
kmmmkkkk
kmmmmmmk
kMMMMMk.
.kkkkk..
"""),
    'great_helm_v2': ('Great helm with a cross on the face.', 12, 1, """
.kkkkkk.
kmmlmcmk
kmmmmcmk
kmmmkkkk
kmmmmcmk
kMMMMMk.
.kkkkk..
"""),
    'great_helm_general': ('A crowned great helm with a crest.', 11, -2, """
..kk.kk..
.kck.kck.
..kkkkkk.
.kmmlmmmk
.kmmmmmmk
.kmmmkkkk
.kmmmmcmk
.kMMMMMk.
..kkkkk..
"""),
    'kettle_hat': ('A steel kettle hat with a wide brim.', 10, 0, """
...kkkk...
..kmmlmk..
..kmmmmk..
kkkkkkkkkk
kMMMMMMMMk
.kkkkkkkk.
"""),
    'kettle_hat_v2': ('A kettle hat with a ridge and a painted brim.', 10, -1, """
....kk....
...kmmk...
..kmmlmk..
..kmmmmk..
kkkkkkkkkk
kccccccCCk
.kkkkkkkk.
"""),
    'sea_morion': ('A crested morion with an upturned brim.', 10, -1, """
....kkk...
...kmmmk..
..kmmlmk..
.kmmmmmmk.
kMkmmmmkMk
.k.kkkk.k.
"""),
    'sea_morion_v2': ('A morion with a red plume.', 10, -3, """
.....kk...
....kcck..
.....kck..
....kkk...
...kmmmk..
..kmmlmk..
.kmmmmmmk.
kMkmmmmkMk
.k.kkkk.k.
"""),
    'spiked_helm': ('A bowl helmet with a tall spike and mail aventail.', 12, -2, """
...k...
...k...
..kmk..
.kmlmk.
kmmmmmk
kmMMMMk
kmk....
kMk....
"""),
    'spiked_helm_v2': ('A spiked helmet with a turban wrapped round the bowl.', 12, -2, """
...k...
...k...
..kmk..
.kmlmk.
kuuuuuk
kmUuUuk
kmk....
kMk....
"""),
    'spiked_helm_general': ('A gilded spiked helmet with a plume.', 11, -4, """
.....kk.
....kcck
....kck.
....k...
...kck..
..kclck.
.kcccccck
.kmmmmmmk
.kmk.....
.kMk.....
"""),
    'spired_helm': ('A tall onion-spired helmet with a cheek flap.', 12, -3, """
...k...
..kmk..
..kmk..
.kmlmk.
kmmmmmk
khhhhhk
kmk....
kMk....
"""),
    'spired_helm_v2': ('A spired helmet with a pennant at the tip.', 12, -4, """
...kcck
...kcck
..kmk..
..kmk..
.kmlmk.
kmmmmmk
khhhhhk
kmk....
kMk....
"""),
    'spired_helm_general': ('A gilded spired helmet with a jewel.', 11, -4, """
....k...
...kck..
...kck..
..kcllk.
.kcchcck
kccccccck
kmhhhhhk.
kmk......
kMk......
"""),
    'mahadipa_helm': ('A rounded bronze helmet with a peaked top and a cloth neck drape.', 12, -1, """
...k...
..kck..
.kccck.
kccllck
kCCCCCk
kbk....
kbk....
.k.....
"""),
    'mahadipa_helm_v2': ('A bronze helmet with a peacock-blue plume.', 12, -3, """
....kk.
...khhk
...khk.
..kck..
.kccck.
kccllck
kCCCCCk
kbk....
kbk....
.k.....
"""),
    'turban': ('A wound cloth turban.', 12, 1, """
.kkkkk.
kuuUuuk
kuuuUuuk
kUkkkkk.
"""),
    'turban_helm': ('A turban wound round a spiked iron bowl.', 12, -1, """
...k...
..kmk..
.kkkkk.
kuuUuuk
kuuuUuuk
kUkkkkk.
"""),
    'turban_helm_v2': ('A turban helmet with a jewel and feather.', 12, -2, """
...kk..
...khk.
..kmk..
.kkkkk.
kuuchuk
kuuuUuuk
kUkkkkk.
"""),
    'pagri': ('A tall pleated pagri with a coloured band.', 12, 0, """
..kkkk.
.kcccck
kccCccck
kuuuuuuk
kkkkkkk.
"""),
    'dolme_helm': ('A heavy iron helmet with a lamp on the brow.', 11, 0, """
...kkk...
..kmmmk..
.kmmlmmk.
kmmmmmmmkk
kMMMMMkcck
kMk...kkk.
.k........
"""),
    'leaf_hood': ('A leaf-green hood with a pointed tip and leaves at the brim.', 10, 0, """
.kk.....
kbbkkk..
.kbbbbk.
..kbbbbbk
.kbbhhbhk
.kbbk..k.
.kbbk....
.kBBk....
..kk.....
"""),
    'scale_crest': ('Garam: a crest of scales running over the head.', 11, 0, """
...kkk..
..khhhk.
.khHhHk.
khHhHk..
kHk.....
"""),
    'fin_crest': ('Garam: a spined fin crest with frills at the jaw.', 10, -1, """
...k.k...
..khkhk..
.khhhhhk.
.khHhHhk.
khHk.....
khk......
khk.......
.k........
"""),
    'bone_crown': ('A crown of bone points.', 12, 0, """
.k.k.kk
klklkllk
kllllllk
.kkkkkk.
"""),
    'giant_mane': ('Barga: a great mane of hair framing the giant\'s head.', 10, -5, """
...kkkkkk...
..khhhhhhk..
.khhkkkkkhk.
khhk......k.
khhk........
khhk........
khhk........
khhhk.......
.khhk.......
..kk........
"""),
    'fox_ears': ('Yeoubi: tall fox ears.', 13, 0, """
.k..k.
kck.kck
kcckcck
"""),
    'jackal_ears': ('Moraeiri: long pointed jackal ears.', 13, -2, """
.k...k.
kck.kck
kck.kck
kcckcck
"""),
}


# ---------------------------------------------------------------------------------------------------------------------
# Capes and standards, drawn behind the body.

CAPES = {
    'general_cape': ('A long cape falling from the shoulders behind the back, lifting at the hem.', False, 7, 9, """
...kcc
..kccc
..kccc
.kcccc
.kCccc
.kCccc
kCcccc
kCCccc
kCCccc
kCCcc.
kCCcc.
kCCCc.
.kCCC.
..kCCk
...kk.
"""),
    'banner_cape': ('A short shoulder cape in the accent colour.', False, 8, 9, """
..kcc
.kccc
.kccc
kCccc
kCCcc
kCCc.
.kCC.
..kk.
"""),
    'sashimono': ('A small banner on a pole strapped to the back, rising above the head.', False, 9, -6, """
kccck
kclck
kccck
kccck
kCCCk
.kkkwk
....w
....w
....w
....w
....w
....w
....w
....w
....w
....w
....w
"""),
    'horsetail_standard': ('A horsetail standard planted at the saddle: a white plume on a tall pole.', True, 7, -8, """
..kck.
.klclk
klllllk
kllllk
.klllk
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
..kwk.
"""),
}


# ---------------------------------------------------------------------------------------------------------------------
# Mounts, drawn on the design grid with the saddle at the rider's hips. A rider sits with hips on row 17 + dy.

HORSE = [
    # Design rows 9-30: the head high at the right, mane down the neck, a long barrel on the back row 17, slender legs.
    "                       Oo       ",
    "                      wooo      ",
    "                     wwoooo     ",
    "                    wwooeooo    ",
    "                   wwoooooooo   ",
    "                  wwoooo  OOoo  ",
    "                 wwoooo     OO  ",
    "                wwoooo          ",
    "   ww ooooooooooooooooooo       ",
    "  wwWoooooooooooooooooooo       ",
    "  wW oooooooooooooooooooo       ",
    "  w  Ooooooooooooooooooo        ",
    "  W  OOooooooooooooooooO        ",
    "  w   OOOOOOOOOOOOOOOOO         ",
    "      oO  Oo       Oo  oO       ",
    "      oO  Oo       Oo  oO       ",
    "      oO  Oo       Oo  oO       ",
    "      o    O       O    o       ",
    "      o    O       O    o       ",
    "      o    O       O    o       ",
    "      l    O       O    l       ",
    "      WW   WW      WW   WW      ",
]


def horse(name: str, comment: str, coat: str | None, rider_dy: int, barding: bool = False, small: bool = False,
          heavy: bool = False) -> tuple[str, Grid, list[str]]:
    rows = list(HORSE)
    top = 9
    if small:
        # A lighter horse: one row shorter in the leg, so it stands a pixel lower under its rider.
        del rows[17]
        top = 10
    g = Grid()
    for dy, row in enumerate(rows):
        for x, c in enumerate(row):
            if c != ' ':
                g.set(x, top + dy, c)
    back = top + 8
    belly = top + 13
    if heavy:
        # Feathered hooves.
        for x in (6, 24):
            g.set(x, 29, 'u')
            g.set(x + 1, 29, 'U')
    if barding:
        for (x, y), c in list(g.cells.items()):
            if back <= y <= belly and c in 'oO' and x >= 5:
                g.set(x, y, 'c' if y == belly else 'H' if c == 'O' else 'h')
        for (x, y), c in list(g.cells.items()):
            if top + 3 <= y < back and c in 'oO' and x <= 23:
                g.set(x, y, 'h')
    # Saddle cloth and saddle, and the rider's leg hanging over the near side with the boot in the stirrup.
    for x in range(11, 18):
        g.set(x, back - 1, 'W')
    for y in range(back, back + 3):
        for x in (12, 13, 14):
            g.set(x, y, 'c' if y < back + 2 else 'C')
    for y in range(back, back + 4):
        g.set(16, y, 'R')
        g.set(17, y, 'R')
    for x in (16, 17, 18):
        g.set(x, back + 4, 'F')
    g.outline()
    extra = [f"@rider 0,{rider_dy}", "@hide-legs"] + ([f"@coat {coat}"] if coat else [])
    return comment, g, extra


CAMEL = [
    # Design rows 7-30: a long neck curving up to the head at the right, a single high hump the rider sits on.
    "                          oo    ",
    "                         oooo   ",
    "                         ooeoo  ",
    "                        oo OOo  ",
    "                       oo       ",
    "                      oo        ",
    "            ooooo    oo         ",
    "          ooooooooo oo          ",
    "        ooooooooooooooo         ",
    "       oooooooooooooooo         ",
    "      ooooooooooooooooo         ",
    "     wOoooooooooooooooO         ",
    "     w OOoooooooooooOO          ",
    "     W   OOOOOOOOOOOO           ",
    "         oO OO    OO oO         ",
    "         oO OO    OO oO         ",
    "          o O     O  o          ",
    "          o O     O  o          ",
    "          o O     O  o          ",
    "          o O     O  o          ",
    "          o O     O  o          ",
    "          o O     O  o          ",
    "          o O     O  o          ",
    "         WW OO   OO  WW         ",
]


def camel() -> tuple[str, Grid, list[str]]:
    g = Grid()
    for dy, row in enumerate(CAMEL):
        for x, c in enumerate(row):
            if c != ' ':
                g.set(x, 7 + dy, c)
    # A saddle rug over the hump and the rider's leg down the flank.
    for x in range(12, 18):
        g.set(x, 13, 'c')
        g.set(x, 14, 'C' if x in (12, 17) else 'c')
    for y in range(14, 18):
        g.set(16, y, 'R')
        g.set(17, y, 'R')
    for x in (16, 17, 18):
        g.set(x, 18, 'F')
    g.outline()
    return ('A tall camel with a high hump and a long neck curving up to the head, a saddle rug over the hump.', g,
            ["@rider 0,-4", "@hide-legs", "@coat #CDAA78"])


def elephant() -> tuple[str, Grid, list[str]]:
    g = Grid()
    top = 12
    # Body.
    for y in range(top + 2, top + 13):
        for x in range(3, 25):
            if y == top + 2 and x in (3, 4, 24):
                continue
            c = 'o'
            if y >= top + 11 or x <= 4:
                c = 'O'
            g.set(x, y, c)
    # Head, ear, tusk and trunk at the right.
    g.stamp(22, top - 1, [
        '..oooo...',
        '.oooooo..',
        'ooooooooo',
        'OOoooeooo',
        'OOOoooooo',
        'OOOooooool',
        'OOOoooookll',
        '.OOoooooo..',
        '..Ooo.ooo..',
        '......ooo..',
        '.......oo..',
        '.......oo..',
        '........o..',
    ])
    # Legs: thick pillars.
    for lx in (5, 10, 17, 21):
        for y in range(top + 13, 30):
            g.set(lx, y, 'O')
            g.set(lx + 1, y, 'o' if lx in (10, 21) else 'O')
            g.set(lx + 2, y, 'O')
        for x in range(lx, lx + 3):
            g.set(x, 30, 'l')
    # Caparison in the culture's colours, and a howdah rail where the rider sits.
    for y in range(top + 3, top + 10):
        for x in range(8, 20):
            g.set(x, y, 'b' if y < top + 9 else 'c')
    for x in (10, 13, 16):
        g.set(x, top + 5, 'c')
    g.stamp(8, top - 2, ['cwwwwwwwwwwc', 'w..........w', 'bbbbbbbbbbbb'])
    g.outline()
    return ('A war elephant under a caparison in the culture\'s colours, a howdah rail on its back.', g,
            ["@rider 0,-5", "@hide-legs", "@coat #8C8C8C"])


MOUNTS = {
    'small_horse': lambda: horse('small_horse', 'A light, quick horse with a dark mane.', None, 0, small=True),
    'steppe_horse': lambda: horse('steppe_horse', 'A stocky steppe pony with a shaggy mane.', None, 0, small=True, heavy=True),
    'desert_horse': lambda: horse('desert_horse', 'A slim desert horse with a high-carried tail.', None, -1),
    'war_horse': lambda: horse('war_horse', 'A tall war horse with feathered hooves.', None, -1, heavy=True),
    'barded_horse': lambda: horse('barded_horse', 'A war horse under a cloth barding in the culture\'s colours.', None, -1, barding=True, heavy=True),
    'camel': camel,
    'war_elephant': elephant,
}


# ---------------------------------------------------------------------------------------------------------------------

def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--content', default='content')
    parser.add_argument('--pack', default='core')
    args = parser.parse_args()
    out = os.path.join(args.content, args.pack, 'sprites', 'parts')
    written = 0
    for name, (comment, fn) in BODIES.items():
        # A giant's front hand hangs four columns further out than a man's.
        fn().write(os.path.join(out, name + '.txt'), comment, ['@hand 4,0'] if name == 'giant_hide' else None)
        written += 1
    for name in HEADS:
        comment, g = head_part(name)
        # A giant's head sits seven rows above a man's: hats and helmets rise with it.
        g.write(os.path.join(out, name + '.txt'), comment, ['@lift 7'] if name == 'giant_head' else None)
        written += 1
    for name, (comment, x, y, rows) in HEADWEAR.items():
        g = Grid()
        g.stamp(x, y, rows)
        g.write(os.path.join(out, name + '.txt'), comment)
        written += 1
    for name, (comment, planted, x, y, rows) in CAPES.items():
        g = Grid()
        g.stamp(x, y, rows)
        g.write(os.path.join(out, name + '.txt'), comment, ['@planted'] if planted else None)
        written += 1
    for name, make in MOUNTS.items():
        comment, g, extra = make()
        g.write(os.path.join(out, name + '.txt'), comment, extra)
        written += 1
    print(f'figures: {written} parts -> {out}')


if __name__ == '__main__':
    main()
