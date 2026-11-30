#!/usr/bin/env python3
"""Generates the five-continent world of Hanul as content: continents, oceans, sea regions, the new cultures and
their units, the lands beyond the sea, harbours, sea lanes, goods and the scenario that plays on all of it.

The Hanul continent (the 60 hand-made regions) is kept as it is drawn; the first run moves it to the middle of the
world map (+700, +400 map units) and tags it with its continent. Every later run is idempotent: generated files are
rewritten, the Hanul regions keep their place and only their goods, harbour flag and sea lanes are refreshed.

Usage:  python3 tools/worldgen/world.py --content content
Then:   node tools/content-check/check.mjs content
        dotnet run --project tools/Hanul.SpriteGen -- --content content --out client/assets/sprites
        python3 tools/mappaint/paint.py --content content --out client/assets/maps
"""
from __future__ import annotations

import argparse
import heapq
import json
import math
import pathlib
import random
import sys
from collections import OrderedDict

import numpy as np

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
from cultures import BALANCE, CULTURES, ROLE_BASE, ROLE_TAGS, SKILL_NUMBERS, SKILL_TEXT, UNTAMED  # noqa: E402
from paths import COST, PATHS, TIER1, TIER2, TIER3  # noqa: E402

SEED = 20261129
HANUL_SHIFT = (700, 400)
WORLD_W, WORLD_H = 1950, 1530

# name ko, name en, description ko, description en, gate day for lanes that cross to it
CONTINENTS = OrderedDict([
    ("hanul", ("한울 대륙", "The Hanul Continent", "세계의 한가운데, 일곱 문화와 긴 길의 대륙.", "The heart of the world: the continent of the seven cultures and the long road.", 0)),
    ("seori", ("서리땅", "The Frostlands", "서리바다 건너 북서쪽. 피오르와 침엽수림, 빙하와 긴 밤의 땅.", "North-west across the Frost Sea: fjords, taiga, glaciers and the long night.", 12)),
    ("byeot", ("볕땅", "Byeotttang, the Sunlands", "향료바다 건너 남서쪽. 큰 사막과 사바나, 거대한 강과 정글의 띠.", "South-west across the Spice Sea: great desert and savanna, a giant river and a belt of jungle.", 12)),
    ("saebyeok", ("새벽땅", "Saebyeokttang, the Dawnlands", "새벽바다 건너 동쪽, 남북으로 긴 두 땅. 안개 산맥과 큰숲과 고원 호수, 옛탑이 가장 많은 곳.", "East across the Dawn Sea, two long lands: mist mountains, the great forest and highland lakes, where the old towers stand thickest.", 30)),
    ("baramseom", ("바람섬 열도", "The Windward Isles", "한울과 새벽땅 사이의 화산섬 사슬과 산호초. 해적의 소굴이자 징검다리 항로.", "A chain of volcanic islands and reefs between Hanul and the Dawnlands: pirate lairs and stepping-stone lanes.", 0)),
    ("kkeut", ("끝땅", "Kkeutttang, the Last Land", "세계의 남쪽 끝, 얼음과 화산. 아홉째 별조각이 있다는 소문만 있다.", "The southern end of the world, ice and volcanoes, where only rumour places the ninth star shard.", 55)),
    ("jamgin", ("잠긴땅", "Jamginttang, the Drowned Lands", "향료바다 한가운데, 긴 침묵 때 바다에 잠긴 옛나라 윤해의 산마루들. 갯벌과 산호와 반쯤 잠긴 궁궐, 썰물에만 드러나는 돌길의 섬들이다.", "The hilltops of Yunhae, the old kingdom the sea swallowed in the Long Silence, standing out of the middle of the Spice Sea: mudflats, coral, half-drowned palaces and stone causeways that surface only at low tide.", 20)),
])
OCEANS = OrderedDict([
    ("frost_sea", ("서리바다", "The Frost Sea", "한울 서북쪽의 차가운 바다. 겨울이면 언다.", "The cold sea north-west of Hanul, frozen in winter.")),
    ("spice_sea", ("향료바다", "The Spice Sea", "남쪽의 따뜻한 바다. 상단의 교역로이자 계절풍의 바다.", "The warm southern sea of the merchant lanes and the monsoon.")),
    ("dawn_sea", ("새벽바다", "The Dawn Sea", "동쪽 바다. 검은 돛의 터이고 여름이면 태풍이 분다.", "The eastern sea, haunt of the Black Sails and of summer typhoons.")),
    ("ice_sea", ("얼음바다", "The Ice Sea", "끝땅을 두른 얼음 바다. 가을과 겨울에는 배가 들지 못한다.", "The icy sea round the Last Land; no ship enters it in autumn or winter.")),
    ("veil_sea", ("물안개바다", "The Veiled Sea", "잠긴땅을 두른 짙은 물안개의 바다. 스무 날이 지나야 안개가 걷히고 뱃길이 열린다.", "The sea of thick mist round the Drowned Lands; only after twenty days does the mist lift and let ships through.")),
])

# (ellipses (cx, cy, rx, ry), region count)
SHAPES = {
    "seori": ([(380, 235, 250, 140), (215, 120, 125, 85), (565, 330, 125, 85), (430, 95, 120, 60)], 40),
    "byeot": ([(430, 965, 255, 215), (330, 1175, 165, 120), (565, 820, 150, 90)], 55),
    "saebyeok": ([(1725, 320, 150, 215), (1715, 1010, 165, 245), (1705, 665, 50, 115)], 60),
    "baramseom": ([(1315, 270, 42, 30), (1360, 360, 30, 46), (1305, 455, 40, 28), (1375, 540, 34, 40), (1310, 640, 46, 30),
                   (1395, 720, 30, 34), (1325, 810, 40, 34), (1410, 895, 34, 28), (1300, 950, 30, 26)], 20),
    "kkeut": ([(1000, 1400, 430, 62), (690, 1410, 165, 55), (1370, 1395, 160, 60)], 20),
}

# Culture seats: (culture key, x, y); untamed seeds hold land for nobody.
SEATS = {
    "seori": [("seorihol", 430, 300), ("dolme_deephold", 220, 150), ("barga_clans", 470, 90)],
    "byeot": [("moraeiri_pack", 480, 800), ("byeotnuri", 300, 980), ("garam_thrones", 560, 1010), ("hornwind", 400, 1150), ("untamed", 260, 1220)],
    "saebyeok": [("solbaram_greatwood", 1730, 260), ("untamed", 1760, 500), ("yeoubi_markets", 1700, 690), ("misttower", 1730, 1000), ("untamed", 1700, 1200)],
    "baramseom": [("black_sails", 1320, 300), ("haein_tidecourt", 1340, 560), ("dueok_fireisles", 1340, 860)],
    "kkeut": [("untamed", 1000, 1400)],
}
SEA_COUNT = 45

# The Drowned Lands are laid out after the drift, in final map units, with their own random stream, in the open middle
# of the Spice Sea; the rest of the world is generated exactly as before. (ellipses, region count, untamed seeds)
LATE_SHAPES = {
    "jamgin": ([(925, 910, 72, 50), (1030, 950, 68, 58), (960, 1035, 80, 44)], 14),
}
LATE_SEATS = {"jamgin": [("untamed", 930, 900), ("untamed", 1040, 960), ("untamed", 960, 1050)]}
# Sea regions of the Veiled Sea that ring the Drowned Lands (x, y, word ko, word en); every harbour of the Drowned
# Lands opens on them, and they open on the gate day of the Drowned Lands.
VEIL_SEAS = [(900, 778, "북쪽", "Northern"), (1140, 895, "동쪽", "Eastern"), (1065, 1112, "남쪽", "Southern"), (815, 965, "서쪽", "Western")]
# The closest any of the Drowned Lands' towns may stand to an older sea region or another continent's town.
# Tide causeways from the Drowned Lands to an older continent: (continent, season whose great ebb bares it). Each runs
# between the closest pair of towns; it is walkable only in the first days of that season.
TIDE_CAUSEWAYS = {"jamgin": [("hanul", "autumn"), ("byeot", "winter")]}
LATE_SEA_CLEARANCE = 62
LATE_LAND_CLEARANCE = 105
LATE_SEED = 20261130
# After the continents are laid out on their old sketch, each drifts this far (map units) towards Hanul, so the oceans
# between them narrow into seas and straits. Region ids, links and lanes come from the sketch and stay the same; the
# sea regions follow the shores around them (see drift()).
DRIFT = {"hanul": (0, 0), "seori": (30, 30), "byeot": (85, -5), "saebyeok": (-95, 20), "baramseom": (-12, 15), "kkeut": (10, -105)}
# A continent may also lean: each region moves a further -k * (y - y0) in x below y0. The Windward Isles' southern
# chain swings west into the open middle of the Spice Sea, the northern isles stay off Hanul's coast.
SHEAR = {"baramseom": (0.4, 640)}
# The closest a sea region may lie to a land region after the drift, in map units.
SEA_CLEARANCE = 46
# How far beyond the outermost land region a sea region may lie.
SEA_RIM = 85

TERRAIN_FOOD = {"plain": 90, "river": 100, "coast": 70, "forest": 60, "hills": 60, "mountain": 40, "steppe": 60, "desert": 35, "jungle": 60}

# Goods by Hanul culture (from the bible's trade table) and by terrain for the new lands.
HANUL_GOODS = {
    "cheonwon": ["silk", "books", "iron", "tea", "salt"],
    "hanmoe": ["timber", "horses", "tea", "furs"],
    "amanagi": ["iron", "pearls", "books"],
    "karamsar": ["horses", "books", "salt", "gems"],
    "eldmark": ["iron", "timber", "horses"],
    "jargai": ["horses", "furs", "salt"],
    "mahadipa": ["spice", "gems", "ivory", "timber"],
}
TERRAIN_GOODS = {
    "plain": ["silk", "tea", "horses"], "river": ["silk", "pearls", "books"], "coast": ["pearls", "salt", "timber"],
    "forest": ["timber", "furs"], "hills": ["iron", "tea"], "mountain": ["iron", "gems"], "steppe": ["horses", "furs"],
    "desert": ["salt", "gems"], "jungle": ["spice", "ivory"],
}
CULTURE_GOODS = {
    "seorihol": ["timber", "furs", "iron"], "dolme_deephold": ["iron", "gems"], "barga_clans": ["furs", "ivory"],
    "moraeiri_pack": ["salt", "gems", "horses"], "byeotnuri": ["gold", "ivory"], "garam_thrones": ["spice", "pearls", "gold"],
    "hornwind": ["ivory", "horses"], "solbaram_greatwood": ["timber", "books"], "misttower": ["books", "gems", "silk"],
    "yeoubi_markets": ["silk", "spice"], "haein_tidecourt": ["pearls"], "black_sails": ["spice", "salt"],
    "dueok_fireisles": ["iron", "gems"], "untamed": ["furs", "gems", "ivory"],
}
PEOPLE_HOMES = {
    "jamgin": [("haein", {"coast", "river"}), ("garam", {"river", "jungle"}), ("yeoubi", {"plain", "hills"})],
    "seori": [("dolme", {"mountain", "hills"}), ("barga", {"steppe"}), ("solbaram", {"forest"})],
    "byeot": [("moraeiri", {"desert"}), ("garam", {"river", "jungle"}), ("yeoubi", {"steppe", "plain"})],
    "saebyeok": [("solbaram", {"forest"}), ("yeoubi", {"jungle", "coast", "plain"}), ("dueok", {"hills", "mountain"})],
    "baramseom": [("haein", {"coast", "jungle"}), ("dueok", {"mountain"})],
    "kkeut": [("barga", {"steppe", "mountain"})],
}
# Place names of the Drowned Lands (no court rules them yet, so they keep the names the sailors gave them).
JAMGIN_NAMES = dict(
    place_a=[("잠긴", "Sunken"), ("물빛", "Glimmer"), ("산호", "Coral"), ("진주", "Pearl"), ("소금", "Salt"), ("갈대", "Reed"), ("밀물", "Floodtide"),
             ("썰물", "Ebbtide"), ("등대", "Beacon"), ("옛왕", "Oldking"), ("물안개", "Seamist"), ("거북", "Turtle"), ("해오라기", "Heron"),
             ("돌다리", "Causeway"), ("종소리", "Bellsound"), ("조개", "Shell"), ("물총새", "Kingfisher"), ("윤해", "Yunhae")],
    place_b=[("섬", "isle"), ("여", "reef"), ("못", "mere"), ("곶", "point"), ("터", "stead"), ("목", "neck"), ("나루", "ferry"), ("언덕", "knoll"),
             ("뻘", "flats"), ("궁", "court")],
)
# A line on what the sea left of old Yunhae, by the ground of a Drowned Lands region.
JAMGIN_TEXT = {
    "coast": ("썰물이면 옛 길바닥이 갯벌 위로 드러나는", "where the old streets surface from the mudflats at every ebb"),
    "river": ("짠물과 단물이 섞이는 물길 사이로 무너진 다리들이 이어지는", "where broken bridges run between channels of salt and fresh water"),
    "jungle": ("맹그로브 뿌리가 옛 궁궐 기둥을 휘감은", "where mangrove roots have wound round the pillars of old palaces"),
    "plain": ("소금기 밴 풀밭 아래 옛 논두렁이 비치는", "where the old paddy banks show beneath salt grass"),
    "forest": ("물에 잠겼다 살아난 숲이 옛 사당을 품은", "where a wood that drowned and grew back cradles old shrines"),
    "hills": ("옛나라 윤해의 산마루가 바다 위로 남은", "where the ridges of old Yunhae still stand above the sea"),
}
JAMGIN_TEXT_CONTINENTS = {"jamgin"}
CULTURE_GOODS["jamgin"] = ["pearls", "spice", "gems", "books", "salt"]
TERRAIN_TEXT = {
    "plain": ("너른 들", "broad fields"), "river": ("강가의 들", "river meadows"), "coast": ("바닷가", "a stretch of coast"),
    "forest": ("깊은 숲", "deep forest"), "hills": ("구릉", "rolling hills"), "mountain": ("험한 산", "steep mountains"),
    "steppe": ("거친 벌판", "open grassland"), "desert": ("사막", "desert"), "jungle": ("정글", "jungle"),
}


def has_batchim(word: str) -> bool:
    c = word[-1]
    return "가" <= c <= "힣" and (ord(c) - 0xAC00) % 28 != 0


def josa(word: str, with_final: str, without: str) -> str:
    return word + (with_final if has_batchim(word) else without)


def load(path: pathlib.Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=OrderedDict)


def keep_hand_fields(old, new):
    """Carries keys written by hand after generation (English name parts and the like) into a regenerated object,
    in the order the file already has, so a re-run leaves an unchanged file unchanged."""
    if not isinstance(old, dict) or not isinstance(new, dict):
        return new
    out = OrderedDict()
    for k, v in old.items():
        out[k] = keep_hand_fields(v, new[k]) if k in new else v
    for k, v in new.items():
        if k not in out:
            out[k] = v
    return out


def dump(path: pathlib.Path, data) -> None:
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


class World:
    def __init__(self, content: pathlib.Path):
        self.content = content
        self.core = content / "core"
        self.rng = random.Random(SEED)
        self.gen = np.random.default_rng(SEED)
        self.cultures = {c["key"]: c for c in CULTURES + [UNTAMED]}
        self.goods = sorted(p.stem for p in (self.core / "goods").glob("*.json"))
        self.noise = self.gen.random((64, 64))
        self.late_keys = []
        self.tides = []  # ((kind, index), (kind, index), season)
        self.cultures["jamgin_names"] = JAMGIN_NAMES

    # ----- the Hanul continent ----------------------------------------------------------------------------------

    def load_hanul(self) -> None:
        self.hanul = []
        self.generated_files = []
        for f in sorted((self.core / "regions").glob("*.json")):
            r = load(f)
            cont = r.get("continent")
            if cont is None or cont == "core:continent/hanul":
                if cont is None:
                    r["position"]["x"] += HANUL_SHIFT[0]
                    r["position"]["y"] += HANUL_SHIFT[1]
                self.hanul.append((f, r))
            else:
                self.generated_files.append(f)
        self.hanul_points = np.array([[r["position"]["x"], r["position"]["y"]] for _, r in self.hanul], dtype=float)
        self.hanul_coastal = np.array([r["terrain"] == "coast" for _, r in self.hanul])

    # ----- geometry ---------------------------------------------------------------------------------------------

    def smooth_noise(self, x: float, y: float) -> float:
        gx, gy = x / 60.0, y / 60.0
        x0, y0 = int(math.floor(gx)), int(math.floor(gy))
        fx, fy = gx - x0, gy - y0
        fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
        n = self.noise
        a = n[y0 % 64, x0 % 64]
        b = n[y0 % 64, (x0 + 1) % 64]
        c = n[(y0 + 1) % 64, x0 % 64]
        d = n[(y0 + 1) % 64, (x0 + 1) % 64]
        return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

    def in_shape(self, key: str, x: float, y: float) -> bool:
        best = -9.0
        for cx, cy, rx, ry in (SHAPES.get(key) or LATE_SHAPES[key])[0]:
            best = max(best, 1 - ((x - cx) / rx) ** 2 - ((y - cy) / ry) ** 2)
        wobble = 0.12 if key in ("baramseom", "jamgin") else 0.32
        return best + (self.smooth_noise(x, y) - 0.5) * wobble > 0

    def in_hanul(self, x: float, y: float) -> bool:
        d = np.hypot(self.hanul_points[:, 0] - x, self.hanul_points[:, 1] - y)
        i = int(np.argmin(d))
        return d[i] < (24 if self.hanul_coastal[i] else 36)

    def is_land(self, x: float, y: float) -> str | None:
        if self.in_hanul(x, y):
            return "hanul"
        for key in list(SHAPES) + self.late_keys:
            if self.in_shape(key, x, y):
                return key
        return None

    def coast_distance(self, x: float, y: float, key: str | None, limit: int = 160) -> float:
        """Distance from a land point to the nearest water (or from a water point to the nearest land)."""
        for step in range(6, limit, 6):
            for k in range(16):
                a = 2 * math.pi * k / 16
                px, py = x + math.cos(a) * step, y + math.sin(a) * step
                land = self.is_land(px, py) is not None
                if (key is not None) != land:
                    return step
        return limit

    @staticmethod
    def farthest_points(candidates: np.ndarray, count: int, start: np.ndarray) -> np.ndarray:
        first = int(np.argmin(np.hypot(candidates[:, 0] - start[0], candidates[:, 1] - start[1])))
        chosen = [first]
        dist = np.hypot(candidates[:, 0] - candidates[first, 0], candidates[:, 1] - candidates[first, 1])
        for _ in range(count - 1):
            i = int(np.argmax(dist))
            chosen.append(i)
            dist = np.minimum(dist, np.hypot(candidates[:, 0] - candidates[i, 0], candidates[:, 1] - candidates[i, 1]))
        return candidates[chosen]

    def place_land(self, key: str, keep_out=None) -> np.ndarray:
        ellipses, count = SHAPES.get(key) or LATE_SHAPES[key]
        xs = [e[0] - e[2] - 40 for e in ellipses] + [e[0] + e[2] + 40 for e in ellipses]
        ys = [e[1] - e[3] - 40 for e in ellipses] + [e[1] + e[3] + 40 for e in ellipses]
        cand = []
        for y in range(int(min(ys)), int(max(ys)), 6):
            for x in range(int(min(xs)), int(max(xs)), 6):
                if self.in_shape(key, x, y) and self.coast_distance(x, y, key, limit=20) >= 14 and (keep_out is None or keep_out(x, y)):
                    cand.append((x + self.rng.uniform(-2, 2), y + self.rng.uniform(-2, 2)))
        cand = np.array(cand)
        centre = np.array([np.mean([e[0] for e in ellipses]), np.mean([e[1] for e in ellipses])])
        pts = self.farthest_points(cand, count, centre)
        # Two relaxation passes pull each point toward the middle of its nearby candidates, evening out the spacing.
        for _ in range(2):
            owner = np.argmin(np.hypot(cand[:, None, 0] - pts[None, :, 0], cand[:, None, 1] - pts[None, :, 1]), axis=1)
            for i in range(len(pts)):
                mine = cand[owner == i]
                if len(mine):
                    pts[i] = mine.mean(axis=0)
        return np.round(pts).astype(int)

    def segment_on(self, key, a, b, steps=8) -> bool:
        for t in range(1, steps):
            x = a[0] + (b[0] - a[0]) * t / steps
            y = a[1] + (b[1] - a[1]) * t / steps
            if not self.in_shape(key, x, y):
                return False
        return True

    @staticmethod
    def gabriel(points: np.ndarray, max_len: float):
        edges = []
        n = len(points)
        for i in range(n):
            for j in range(i + 1, n):
                a, b = points[i], points[j]
                d = math.dist(a, b)
                if d > max_len:
                    continue
                m = (a + b) / 2
                r = d / 2
                ok = True
                for k in range(n):
                    if k != i and k != j and math.dist(points[k], m) < r - 1e-6:
                        ok = False
                        break
                if ok:
                    edges.append((i, j))
        return edges

    @staticmethod
    def components(n, edges):
        parent = list(range(n))

        def find(x):
            while parent[x] != x:
                parent[x] = parent[parent[x]]
                x = parent[x]
            return x

        for a, b in edges:
            parent[find(a)] = find(b)
        groups = {}
        for i in range(n):
            groups.setdefault(find(i), []).append(i)
        return list(groups.values())

    def connect(self, points, edges, max_bridge):
        """Joins components with their shortest bridges while one shorter than max_bridge exists."""
        while True:
            comps = self.components(len(points), edges)
            if len(comps) == 1:
                return edges
            best = None
            for ci in range(len(comps)):
                for cj in range(ci + 1, len(comps)):
                    for a in comps[ci]:
                        for b in comps[cj]:
                            d = math.dist(points[a], points[b])
                            if best is None or d < best[0]:
                                best = (d, a, b)
            if best[0] > max_bridge:
                return edges
            edges.append((best[1], best[2]))

    # ----- land of the new continents ---------------------------------------------------------------------------

    def terrain(self, key: str, x: float, y: float, coast: float) -> str:
        n = self.smooth_noise(x * 1.7 + 311, y * 1.7 + 97)
        r = self.rng.random()
        if key == "seori":
            if coast < 26:
                return "coast"
            if y < 120:
                return "steppe" if n < 0.6 else "mountain"
            if n > 0.66:
                return "mountain"
            if x < 300 and n > 0.45:
                return "hills"
            return "forest" if n < 0.5 or r < 0.5 else "hills"
        if key == "byeot":
            river = abs(x - (560 + 60 * math.sin(y / 90.0))) < 34 and 860 < y < 1180
            if river:
                return "river"
            if coast < 22 and y > 900:
                return "coast"
            if y < 880:
                return "desert" if n < 0.7 else "hills"
            if y < 1080:
                return "steppe" if n < 0.62 else ("hills" if n < 0.75 else "plain")
            return "jungle" if n < 0.7 else "river"
        if key == "saebyeok":
            if coast < 22:
                return "coast"
            if y < 560:
                if abs(x - 1730) < 30 and n > 0.4:
                    return "mountain"
                return "forest" if n < 0.72 else "hills"
            if y < 780:
                return "jungle" if n < 0.6 else "coast"
            if n > 0.62:
                return "mountain"
            if n > 0.45:
                return "hills"
            return "river" if r < 0.35 else "plain"
        if key == "baramseom":
            if n > 0.62:
                return "mountain"
            return "coast" if r < 0.65 else "jungle"
        if key == "kkeut":
            return "mountain" if n > 0.55 else ("coast" if coast < 18 else "steppe")
        if key == "jamgin":
            # Old hilltops above mudflats, mangrove and lagoon; most of it is shore.
            if n > 0.62:
                return "hills"
            if coast < 10:
                return "coast"
            if n < 0.42:
                return "jungle" if r < 0.55 else "river"
            return "plain" if r < 0.6 else ("forest" if r < 0.8 else "river")
        raise KeyError(key)

    def build_continent(self, key: str, keep_out=None):
        pts = self.place_land(key, keep_out)
        bridge = 90 if key != "baramseom" else 0
        edges = [e for e in self.gabriel(pts.astype(float), 115) if self.segment_on(key, pts[e[0]], pts[e[1]])]
        if bridge:
            edges = self.connect(pts.astype(float), edges, 140)
        regions = []
        for i, (x, y) in enumerate(pts):
            coast = self.coast_distance(x, y, key)
            regions.append(dict(x=int(x), y=int(y), coast=coast, terrain=self.terrain(key, x, y, coast), links=set(), roads=set()))
        for a, b in edges:
            regions[a]["links"].add(b)
            regions[b]["links"].add(a)

        # Cultures: every region goes to the seat nearest along the land graph.
        seats = SEATS.get(key) or LATE_SEATS[key]
        seat_index = []
        for culture, sx, sy in seats:
            d = [math.dist((r["x"], r["y"]), (sx, sy)) for r in regions]
            order = sorted(range(len(regions)), key=lambda i: d[i])
            seat_index.append(next(i for i in order if i not in seat_index))
        dist = [math.inf] * len(regions)
        owner = [-1] * len(regions)
        heap = []
        for s, i in enumerate(seat_index):
            dist[i] = 0
            owner[i] = s
            heapq.heappush(heap, (0, i, s))
        while heap:
            d, i, s = heapq.heappop(heap)
            if d > dist[i]:
                continue
            for j in sorted(regions[i]["links"]):
                nd = d + math.dist((regions[i]["x"], regions[i]["y"]), (regions[j]["x"], regions[j]["y"]))
                if nd < dist[j]:
                    dist[j] = nd
                    owner[j] = s
                    heapq.heappush(heap, (nd, j, s))
        for i, r in enumerate(regions):
            if owner[i] < 0:
                # An islet with no land link: the nearest seat by sea takes it.
                owner[i] = min(range(len(seats)), key=lambda s: math.dist((r["x"], r["y"]), seats[s][1:]))
            r["culture"] = seats[owner[i]][0]
            r["capital"] = i in seat_index and seats[seat_index.index(i)][0] != "untamed"
            r["continent"] = key
        # Long roads join the capitals of the continent along the quickest land paths.
        caps = [i for i in seat_index if regions[i]["capital"]]
        for a in range(len(caps)):
            for b in range(a + 1, len(caps)):
                path = self.shortest(regions, caps[a], caps[b])
                if path and len(path) <= 9:
                    for u, v in zip(path, path[1:]):
                        regions[u]["roads"].add(v)
                        regions[v]["roads"].add(u)
        return regions

    @staticmethod
    def shortest(regions, a, b):
        dist = {a: 0.0}
        prev = {}
        heap = [(0.0, a)]
        while heap:
            d, i = heapq.heappop(heap)
            if i == b:
                break
            if d > dist[i]:
                continue
            for j in sorted(regions[i]["links"]):
                nd = d + math.dist((regions[i]["x"], regions[i]["y"]), (regions[j]["x"], regions[j]["y"]))
                if nd < dist.get(j, math.inf):
                    dist[j] = nd
                    prev[j] = i
                    heapq.heappush(heap, (nd, j))
        if b not in dist:
            return None
        path = [b]
        while path[-1] != a:
            path.append(prev[path[-1]])
        return path[::-1]

    # ----- the sea ----------------------------------------------------------------------------------------------

    def ocean_of(self, x, y) -> str:
        if y >= 1300:
            return "ice_sea"
        if x >= 1200:
            return "dawn_sea"
        if y < 640 and x < 1000:
            return "frost_sea"
        return "spice_sea"

    def build_sea(self):
        cand = []
        for y in range(20, WORLD_H - 20, 14):
            for x in range(20, WORLD_W - 20, 14):
                if self.is_land(x, y) is None and 42 <= self.coast_distance(x, y, None, limit=132) < 132:
                    # Sea regions hug the coasts; the open ocean between them is crossed along the lanes.
                    cand.append((x, y))
        cand = np.array(cand, dtype=float)
        pts = self.farthest_points(cand, SEA_COUNT, np.array([1000.0, 720.0]))
        return [dict(x=int(x), y=int(y), ocean=self.ocean_of(x, y), links=set()) for x, y in pts]

    # ----- names, goods, villages -------------------------------------------------------------------------------

    def name_for(self, culture: str, used: set) -> tuple[str, str]:
        c = self.cultures[culture]
        for _ in range(400):
            a = self.rng.choice(c["place_a"])
            b = self.rng.choice(c["place_b"])
            ko = a[0] + b[0]
            en = a[1] + b[1]
            if en not in used and ko not in used:
                used.add(en)
                used.add(ko)
                return ko, en
        raise RuntimeError(f"out of names for {culture}")

    def goods_for(self, culture: str, terrain: str) -> list[str]:
        pool = CULTURE_GOODS.get(culture, []) + TERRAIN_GOODS[terrain]
        first = self.rng.choice(TERRAIN_GOODS[terrain])
        out = [first]
        if self.rng.random() < 0.55:
            second = self.rng.choice(pool)
            if second not in out:
                out.append(second)
        return [g for g in out if g in self.goods]

    # ----- writing ----------------------------------------------------------------------------------------------

    def run(self) -> None:
        self.load_hanul()
        used_names = set()
        for _, r in self.hanul:
            used_names.add(r["names"]["en"])
            used_names.add(r["names"]["ko"])
        used_ids = {r["id"] for _, r in self.hanul}

        land = []  # dicts with id and fields
        for key in SHAPES:
            regions = self.build_continent(key)
            base = len(land)
            for r in regions:
                ko, en = self.name_for(r["culture"], used_names)
                rid = "core:region/" + "".join(ch for ch in en.lower().replace(" ", "_").replace("-", "_") if ch.isalnum() or ch == "_")
                while rid in used_ids:
                    rid += "_b"
                used_ids.add(rid)
                r["id"] = rid
                r["ko"], r["en"] = ko, en
            for r in regions:
                r["links"] = {base + j for j in r["links"]}
                r["roads"] = {base + j for j in r["roads"]}
            land.extend(regions)

        seas = self.build_sea()
        sea_names = {}
        for s in seas:
            oko, oen = OCEANS[s["ocean"]][:2]
            sea_names.setdefault(s["ocean"], 0)
            sea_names[s["ocean"]] += 1
        counters = {k: 0 for k in OCEANS}
        sea_words = [("북쪽", "Northern"), ("남쪽", "Southern"), ("서쪽", "Western"), ("동쪽", "Eastern"), ("먼", "Outer"), ("안쪽", "Inner"),
                     ("고요한", "Still"), ("거친", "Rough"), ("푸른", "Blue"), ("검은", "Black"), ("흰", "White"), ("깊은", "Deep"), ("붉은", "Red"), ("안개", "Misty")]
        for s in seas:
            oko, oen = OCEANS[s["ocean"]][:2]
            word = sea_words[counters[s["ocean"]] % len(sea_words)]
            extra = counters[s["ocean"]] // len(sea_words)
            counters[s["ocean"]] += 1
            s["ko"] = f"{word[0]} {oko}" + (f" {extra + 1}" if extra else "")
            s["en"] = f"{word[1]} " + oen.replace("The ", "") + (f" {extra + 1}" if extra else "")
            s["id"] = "core:region/sea_" + s["en"].lower().replace(" ", "_")

        # Every coastal region of a new continent, every Hanul coast region and every isle is a candidate harbour; it
        # links to its nearest sea region (and a second one close by), if one lies within reach.
        sea_pts = np.array([[s["x"], s["y"]] for s in seas], dtype=float)
        harbours = []  # (kind, index, x, y, continent)
        for i, r in enumerate(land):
            if r["coast"] <= 42 or r["continent"] == "baramseom":
                harbours.append(("new", i, r["x"], r["y"], r["continent"]))
        for i, (_, r) in enumerate(self.hanul):
            x, y = r["position"]["x"], r["position"]["y"]
            if r["terrain"] == "coast" or (r["terrain"] == "river" and self.coast_distance(x, y, "hanul") <= 24):
                harbours.append(("hanul", i, x, y, "hanul"))
        port_links = {}  # (kind, index) -> [sea indices]
        sea_ports = {k: [] for k in range(len(seas))}
        for kind, i, x, y, cont in harbours:
            d = np.hypot(sea_pts[:, 0] - x, sea_pts[:, 1] - y)
            order = np.argsort(d)
            chosen = [int(order[0])] if d[order[0]] < 190 else []
            if chosen and d[order[1]] < min(150, d[order[0]] * 1.35):
                chosen.append(int(order[1]))
            if chosen:
                port_links[(kind, i)] = chosen
                for s in chosen:
                    sea_ports[s].append((kind, i, cont))
        # Each continent keeps at least a few harbours; each culture at least one.
        for i, r in enumerate(land):
            r["port"] = ("new", i) in port_links
        for culture in {r["culture"] for r in land}:
            if not any(r["port"] for r in land if r["culture"] == culture):
                own = [i for i, r in enumerate(land) if r["culture"] == culture]
                best = min(own, key=lambda i: land[i]["coast"])
                d = np.hypot(sea_pts[:, 0] - land[best]["x"], sea_pts[:, 1] - land[best]["y"])
                s = int(np.argmin(d))
                port_links[("new", best)] = [s]
                sea_ports[s].append(("new", best, land[best]["continent"]))
                land[best]["port"] = True

        sea_edges = self.gabriel(sea_pts, 330)
        sea_edges = self.connect(sea_pts, sea_edges, 10_000)
        for a, b in sea_edges:
            seas[a]["links"].add(b)
            seas[b]["links"].add(a)

        gates = {k: v[4] for k, v in CONTINENTS.items()}
        ocean_gate = {"frost_sea": 12, "spice_sea": 12, "dawn_sea": 30, "ice_sea": 55}
        for s_i, s in enumerate(seas):
            touching = sorted({cont for _, _, cont in sea_ports[s_i]})
            # The age of discovery: the waters of a far continent open on its gate day, for its own ships too, and the
            # open ocean on the gate of the ocean. Hanul and the isles sail from the first day.
            s["opens"] = max(gates[c] for c in touching) if touching else ocean_gate[s["ocean"]]
            closed = []
            if s["ocean"] == "frost_sea" and (not touching or touching != ["hanul"]):
                closed = ["winter"]
            elif s["ocean"] == "ice_sea":
                closed = ["autumn", "winter"]
            elif s["ocean"] == "dawn_sea" and s["x"] > 1450 and not touching:
                closed = ["summer"]
            elif s["ocean"] == "spice_sea" and s["y"] > 1050 and not touching:
                closed = ["summer"]
            s["closed"] = closed

        self.drift(land, seas)
        self.add_late_lands(land, seas, port_links, used_names, used_ids)
        self.write(land, seas, port_links)

    def add_late_lands(self, land, seas, port_links, used_names, used_ids) -> None:
        """Lays the Drowned Lands into the open middle of the Spice Sea, after the drift and with their own random
        stream, so every older region, sea and lane comes out exactly as before. Their harbours open only on the
        Veiled Sea that rings them, whose lanes link to the nearest older seas."""
        main_rng = self.rng
        self.rng = random.Random(LATE_SEED)
        try:
            for key in LATE_SHAPES:
                self.late_keys.append(key)
                older = np.array([[r["position"]["x"], r["position"]["y"]] for _, r in self.hanul] + [[r["x"], r["y"]] for r in land], dtype=float)
                sea_pts = np.array([[s["x"], s["y"]] for s in seas], dtype=float)

                def keep_out(x, y, older=older, sea_pts=sea_pts):
                    return (np.min(np.hypot(older[:, 0] - x, older[:, 1] - y)) >= LATE_LAND_CLEARANCE
                            and np.min(np.hypot(sea_pts[:, 0] - x, sea_pts[:, 1] - y)) >= LATE_SEA_CLEARANCE)

                regions = self.build_continent(key, keep_out)
                base = len(land)
                for r in regions:
                    ko, en = self.name_for("jamgin_names", used_names)
                    rid = "core:region/" + "".join(ch for ch in en.lower().replace(" ", "_").replace("-", "_") if ch.isalnum() or ch == "_")
                    while rid in used_ids:
                        rid += "_b"
                    used_ids.add(rid)
                    r["id"] = rid
                    r["ko"], r["en"] = ko, en
                    r["links"] = {base + j for j in r["links"]}
                    r["roads"] = {base + j for j in r["roads"]}
                land.extend(regions)

                # The Veiled Sea: a ring of sea regions round the new land.
                first = len(seas)
                pts = np.array([[r["x"], r["y"]] for r in regions], dtype=float)
                all_land = np.vstack([older, pts])
                for x, y, wko, wen in VEIL_SEAS:
                    clear = float(np.min(np.hypot(all_land[:, 0] - x, all_land[:, 1] - y)))
                    if clear < SEA_CLEARANCE:
                        raise RuntimeError(f"veil sea at {x},{y} is only {clear:.0f} from land")
                    oko, oen = OCEANS["veil_sea"][:2]
                    seas.append(dict(x=x, y=y, ocean="veil_sea", links=set(), ko=f"{wko} {oko}", en=f"{wen} " + oen.replace("The ", ""),
                                     id="core:region/sea_" + f"{wen} {oen.replace('The ', '')}".lower().replace(" ", "_"),
                                     opens=CONTINENTS[key][4], closed=[]))
                ring = list(range(first, len(seas)))
                for a, b in zip(ring, ring[1:] + ring[:1]):
                    seas[a]["links"].add(b)
                    seas[b]["links"].add(a)
                for v in ring:
                    older_seas = sorted(range(first), key=lambda j: math.dist((seas[j]["x"], seas[j]["y"]), (seas[v]["x"], seas[v]["y"])))
                    for j in older_seas[:2]:
                        if math.dist((seas[j]["x"], seas[j]["y"]), (seas[v]["x"], seas[v]["y"])) < 300:
                            seas[v]["links"].add(j)
                            seas[j]["links"].add(v)
                # Harbours face outward: each sea of the ring takes the two towns nearest it (a harbour's lane cuts a
                # bay into the land on the map, so a port in the middle of the isles would split them).
                for r in regions:
                    r["port"] = False
                for v in ring:
                    near = sorted(range(len(regions)), key=lambda k: math.dist((regions[k]["x"], regions[k]["y"]), (seas[v]["x"], seas[v]["y"])))
                    for k in near[:2]:
                        regions[k]["port"] = True
                        port_links.setdefault(("new", base + k), []).append(v)
                # The causeways: the closest town pair between this land and each older continent named.
                for other, season in TIDE_CAUSEWAYS.get(key, []):
                    ends = ([("hanul", i, r["position"]["x"], r["position"]["y"]) for i, (_, r) in enumerate(self.hanul)] if other == "hanul"
                            else [("new", i, r["x"], r["y"]) for i, r in enumerate(land[:base]) if r["continent"] == other])
                    best = min(((math.dist((r["x"], r["y"]), (x, y)), k, kind, i) for k, r in enumerate(regions) for kind, i, x, y in ends))
                    self.tides.append((("new", base + best[1]), (best[2], best[3]), season))
                if not any(r["port"] for r in regions):
                    raise RuntimeError(f"{key} has no harbour")
        finally:
            self.rng = main_rng

    def tide_links(self, end, land) -> list:
        """The tide causeways that start at a town, as links to write into its neighbours."""
        def rid(e):
            return self.hanul[e[1]][1]["id"] if e[0] == "hanul" else land[e[1]]["id"]
        out = []
        for a, b, season in self.tides:
            if end in (a, b):
                out.append(OrderedDict(region=rid(b if end == a else a), tide=season))
        return out

    def drift(self, land, seas) -> None:
        """Moves each generated continent by its DRIFT and lets every sea region follow the continents around it.

        A sea region moves by the drifts of the continents weighted by the inverse square of their distance (from the
        sketch), then is pushed out of any land region's clearance. Hanul does not move, so its files are untouched.
        """
        hanul = [(r["position"]["x"], r["position"]["y"]) for _, r in self.hanul]
        sketch = {"hanul": np.array(hanul, dtype=float)}
        for key in SHAPES:
            sketch[key] = np.array([(r["x"], r["y"]) for r in land if r["continent"] == key], dtype=float)
        for r in land:
            dx, dy = DRIFT[r["continent"]]
            k, y0 = SHEAR.get(r["continent"], (0.0, 0.0))
            r["x"] += dx - int(round(k * max(0, r["y"] - y0)))
            r["y"] += dy
        moved = np.array(hanul + [(r["x"], r["y"]) for r in land], dtype=float)
        lo, hi = moved.min(axis=0) - SEA_RIM, moved.max(axis=0) + SEA_RIM
        for s in seas:
            wsum, ox, oy = 0.0, 0.0, 0.0
            for key, pts in sketch.items():
                d = float(np.min(np.hypot(pts[:, 0] - s["x"], pts[:, 1] - s["y"])))
                w = 1.0 / max(20.0, d) ** 2
                wsum += w
                ox += w * DRIFT[key][0]
                oy += w * DRIFT[key][1]
            x, y = s["x"] + ox / wsum, s["y"] + oy / wsum
            # the outer ring of open ocean is drawn in towards the land, so the map is not mostly empty sea
            x, y = min(max(x, lo[0]), hi[0]), min(max(y, lo[1]), hi[1])
            for _ in range(60):
                d = np.hypot(moved[:, 0] - x, moved[:, 1] - y)
                i = int(np.argmin(d))
                if d[i] >= SEA_CLEARANCE:
                    break
                ux, uy = (x - moved[i, 0]) / max(d[i], 1e-6), (y - moved[i, 1]) / max(d[i], 1e-6)
                x += ux * 3
                y += uy * 3
            s["x"], s["y"] = int(round(x)), int(round(y))

    def write(self, land, seas, port_links) -> None:
        for f in self.generated_files:
            f.unlink()
        for folder in ("continents",):
            (self.core / folder).mkdir(exist_ok=True)
        for f in (self.core / "continents").glob("*.json"):
            f.unlink()
        for key, (ko, en, dko, den, _) in CONTINENTS.items():
            dump(self.core / "continents" / f"{key}.json", OrderedDict(
                id=f"core:continent/{key}", names=dict(ko=ko, en=en), description=dict(ko=dko, en=den)))
        for key, (ko, en, dko, den) in OCEANS.items():
            dump(self.core / "continents" / f"{key}.json", OrderedDict(
                id=f"core:continent/{key}", names=dict(ko=ko, en=en), description=dict(ko=dko, en=den), ocean=True))

        self.write_cultures()
        self.write_paths()

        def sea_link(s):
            return OrderedDict(region=seas[s]["id"])

        # Hanul regions: goods, harbour flag and sea lanes refreshed; everything hand-made stays.
        for i, (f, r) in enumerate(self.hanul):
            culture = r["culture"].split("/")[-1]
            pool = HANUL_GOODS[culture]
            local = self.rng.choice([g for g in TERRAIN_GOODS[r["terrain"]] if g in pool] or pool)
            goods = [local]
            other = self.rng.choice(pool)
            if other != local and self.rng.random() < 0.6:
                goods.append(other)
            out = OrderedDict()
            for k, v in r.items():
                if k in ("continent", "port", "goods", "kind"):
                    continue
                out[k] = v
                if k == "description":
                    out["continent"] = "core:continent/hanul"
            out["neighbours"] = [n for n in r["neighbours"] if not n["region"].startswith("core:region/sea_")]
            if ("hanul", i) in port_links:
                out["port"] = True
                out["neighbours"] += [sea_link(s) for s in port_links[("hanul", i)]]
            out["neighbours"] += self.tide_links(("hanul", i), land)
            out["goods"] = [f"core:good/{g}" for g in goods]
            order = ["id", "names", "description", "continent", "culture", "terrain", "position", "capital", "shard", "city", "food", "port", "goods", "neighbours", "peoples"]
            dump(f, OrderedDict((k, out[k]) for k in order if k in out))

        # New land.
        for i, r in enumerate(land):
            culture = r["culture"]
            c = self.cultures[culture]
            t = TERRAIN_TEXT[r["terrain"]]
            goods = self.goods_for("jamgin" if r["continent"] == "jamgin" else culture, r["terrain"])
            gko = "·".join(self.good_names[g][0] for g in goods)
            gen = " and ".join(self.good_names[g][1].lower() for g in goods)
            cont_ko, cont_en = CONTINENTS[r["continent"]][:2]
            if culture == "untamed":
                dko = f"{cont_ko}의 {t[0]}. 아직 어느 깃발도 꽂히지 않았고, {josa(gko, '이', '가')} 난다."
                den = f"{t[1].capitalize()} of {cont_en.replace('The ', 'the ')} where no banner flies yet; it yields {gen}."
            else:
                dko = f"{cont_ko} {c['names'][0]}의 {t[0]}. {josa(gko, '이', '가')} 난다."
                den = f"{t[1].capitalize()} of the {c['names'][1]} in {cont_en.replace('The ', 'the ')}, yielding {gen}."
            if r["continent"] in JAMGIN_TEXT_CONTINENTS:
                jko, jen = JAMGIN_TEXT.get(r["terrain"], JAMGIN_TEXT["coast"])
                dko = f"{jko} 땅. {josa(gko, '이', '가')} 나고, 아직 어느 깃발도 꽂히지 않았다."
                den = f"Land {jen}; it yields {gen}, and no banner flies over it yet."
            if r["capital"]:
                dko = f"{c['names'][0]}의 도읍. " + dko
                den = f"Seat of the {c['names'][1]}. " + den
            food = max(25, TERRAIN_FOOD[r["terrain"]] + self.rng.randint(-10, 10))
            walls = 3 if r["capital"] else (0 if culture == "untamed" else self.rng.choice([1, 1, 2]))
            neighbours = []
            for j in sorted(r["links"], key=lambda j: land[j]["id"]):
                link = OrderedDict(region=land[j]["id"])
                if j in r["roads"]:
                    link["road"] = True
                neighbours.append(link)
            if r["port"]:
                neighbours += [sea_link(s) for s in port_links[("new", i)]]
            neighbours += self.tide_links(("new", i), land)
            data = OrderedDict(
                id=r["id"], names=dict(ko=r["ko"], en=r["en"]), description=dict(ko=dko, en=den),
                continent=f"core:continent/{r['continent']}", culture=f"core:culture/{culture}", terrain=r["terrain"],
                position=dict(x=r["x"], y=r["y"]))
            if r["capital"]:
                data["capital"] = True
            data["city"] = dict(names=dict(ko=r["ko"], en=r["en"]), walls=walls)
            data["food"] = food
            if r["port"]:
                data["port"] = True
            data["goods"] = [f"core:good/{g}" for g in goods]
            data["neighbours"] = neighbours
            villages = []
            for people, terrains in PEOPLE_HOMES[r["continent"]]:
                if r["terrain"] in terrains and not r["capital"] and self.rng.random() < 0.35:
                    villages.append(f"core:people/{people}")
            if villages:
                data["peoples"] = villages[:2]
            dump(self.core / "regions" / f"{r['id'].split('/')[-1]}.json", data)

        # Sea regions: links to other seas and to the harbours that open on them.
        reverse = {}
        for (kind, i), ss in port_links.items():
            rid = self.hanul[i][1]["id"] if kind == "hanul" else land[i]["id"]
            for s in ss:
                reverse.setdefault(s, []).append(rid)
        for s_i, s in enumerate(seas):
            oko, oen, dko, den = OCEANS[s["ocean"]]
            neighbours = [OrderedDict(region=seas[j]["id"]) for j in sorted(s["links"], key=lambda j: seas[j]["id"])]
            neighbours += [OrderedDict(region=rid) for rid in sorted(reverse.get(s_i, []))]
            data = OrderedDict(
                id=s["id"], names=dict(ko=s["ko"], en=s["en"]), description=dict(ko=dko, en=den), kind="sea",
                continent=f"core:continent/{s['ocean']}", culture="core:culture/untamed", terrain="coast",
                position=dict(x=s["x"], y=s["y"]), city=dict(names=dict(ko=s["ko"], en=s["en"]), walls=0), food=0,
                neighbours=neighbours)
            if s["closed"]:
                data["closed"] = s["closed"]
            if s["opens"]:
                data["opensDay"] = s["opens"]
            dump(self.core / "regions" / f"{s['id'].split('/')[-1]}.json", data)

        # Scenarios: the world war stays on the Hanul continent; the great age plays on all five and the isles.
        ww = self.core / "scenarios" / "world_war.json"
        data = load(ww)
        out = OrderedDict()
        for k, v in data.items():
            if k == "continents":
                continue
            out[k] = v
            if k == "description":
                out["continents"] = ["core:continent/hanul"]
        dump(ww, out)
        dump(self.core / "scenarios" / "five_continents.json", OrderedDict(
            id="core:scenario/five_continents",
            names=dict(ko="큰 바다의 시대: 다섯 대륙", en="The Age of the Great Sea: Five Continents"),
            description=dict(
                ko="한울 대륙의 일곱 세력과 바다 너머 열세 세력, 그리고 그 땅 곳곳의 영주령들. 처음에는 저마다 제 대륙만 알고, 항로가 열리는 대로 탐험과 교역과 정복이 바다를 건넌다. 끝땅과 새벽땅의 야생, 그리고 물안개가 걷히면 드러나는 잠긴땅의 섬들은 깃발을 먼저 꽂는 자의 것이다.",
                en="The seven realms of Hanul, thirteen beyond the sea, and the lesser lordships scattered through their lands. Each knows only its own continent at first; as the lanes open, exploration, trade and conquest cross the water. The wilds of the Last Land and the Dawnlands, and the isles of the Drowned Lands once the mist lifts, go to whoever plants a banner first."),
            frontierArmies=1, levy=50, calendar="core:calendar/hanul", season="spring", wars="neighbours",
            minorLords=OrderedDict(perCulture=2, regionsPerLord=5, holds=2, names=dict(ko="{0} 영주령", en="Lordship of {0}"))))

    def write_paths(self) -> None:
        """Each new culture's doctrine path and wonder, once the realm layer's doctrines are in the content."""
        doctrines, buildings = self.core / "doctrines", self.core / "buildings"
        if not doctrines.is_dir() or not buildings.is_dir():
            return

        def effects(rows):
            out = []
            for row in rows:
                e = OrderedDict(stat=row[0], value=row[1])
                if len(row) > 2:
                    e["terrain"] = row[2]
                out.append(e)
            return out

        for key, path in PATHS.items():
            ids = [f"core:doctrine/{key}_{d[0]}" for d in path["doctrines"]]
            for tier, (d, did) in enumerate(zip(path["doctrines"], ids), start=2):
                name, branch, ko, en, dko, den, rows = d
                generic = {2: TIER1, 3: TIER2, 4: TIER3}[tier][branch]
                requires = [f"core:doctrine/{generic}"] if tier == 2 else [ids[tier - 3], f"core:doctrine/{generic}"]
                data = OrderedDict(id=did, names=dict(ko=ko, en=en), description=dict(ko=dko, en=den), branch=branch,
                                   tier=tier, cost=COST[tier], culture=f"core:culture/{key}", requires=requires)
                if tier == 4:
                    data["apex"] = True
                data["effects"] = effects(rows)
                dump(doctrines / f"{key}_{name}.json", data)
            wid, ko, en, dko, den, rows = path["wonder"]
            dump(buildings / f"{wid}.json", OrderedDict(
                id=f"core:building/{wid}", names=dict(ko=ko, en=en), description=dict(ko=dko, en=den), cost=900, days=40,
                culture=f"core:culture/{key}", doctrine=ids[-1], seat=True, wonder=True, upkeep=4, effects=effects(rows)))

    def write_cultures(self) -> None:
        self.good_names = {}
        for g in self.goods:
            d = load(self.core / "goods" / f"{g}.json")
            self.good_names[g] = (d["names"]["ko"], d["names"]["en"])
        keys = [c["key"] for c in CULTURES] + ["untamed"]
        for f in (self.core / "units").glob("*.json"):
            u = load(f)
            if u["culture"].split("/")[-1] in keys:
                f.unlink()
        for key in keys:
            c = self.cultures[key]
            unit_ids = []
            for role, u in c["units"].items():
                uid = f"core:unit/{key}_{role}"
                unit_ids.append(uid)
                stats = OrderedDict(ROLE_BASE[role])
                for stat, delta in u.get("adj", {}).items():
                    if stat in ("speed", "range"):
                        base = float(stats[stat])
                        value = float(delta) if not str(delta).startswith(("-", "+")) else base + float(delta)
                        stats[stat] = f"{value:.1f}".rstrip("0").rstrip(".")
                    else:
                        stats[stat] = max(0, stats.get(stat, 0) + delta)
                for stat, delta in BALANCE.get(f"{key}_{role}", {}).items():
                    stats[stat] = max(0, stats.get(stat, 0) + delta)
                stats["morale"] = min(100, stats["morale"])
                sprite = OrderedDict()
                for part in ("head", "body", "helmet", "weapon", "shield", "mount", "cape"):
                    if part in u:
                        sprite[part] = u[part]
                tags = list(u.get("role_tags", ROLE_TAGS[role])) + [t for t in u.get("tags", []) if t not in ROLE_TAGS[role]]
                dump(self.core / "units" / f"{key}_{role}.json", OrderedDict(
                    id=uid, culture=f"core:culture/{key}", role=role, names=dict(ko=u["ko"], en=u["en"]),
                    description=dict(ko=u["d"][0], en=u["d"][1]), stats=stats, sprite=sprite, tags=tags))
            skills = []
            for sid, kind, ko, en in c["skills"]:
                tko, ten = SKILL_TEXT[kind]
                s = OrderedDict(id=sid, kind=kind, names=dict(ko=ko, en=en), description=dict(ko=f"{ko}: {tko}", en=f"{en}: {ten[0].upper() + ten[1:]}"))
                s.update(SKILL_NUMBERS[kind])
                skills.append(s)
            infantry = c["units"]["infantry"]
            general_sprite = OrderedDict(body=infantry["body"], helmet=infantry["helmet"], weapon=infantry["weapon"], cape="general_cape")
            if "head" in infantry:
                general_sprite = OrderedDict(body=infantry["body"], helmet=infantry["helmet"], weapon=infantry["weapon"], cape="general_cape")
            music, meter, mood = c["music"]
            walls, roofs, landmark, layout = c["architecture"]
            data = OrderedDict(
                id=f"core:culture/{key}", names=dict(ko=c["names"][0], en=c["names"][1]),
                adjective=dict(ko=c["adjective"][0], en=c["adjective"][1]), tagline=dict(ko=c["tagline"][0], en=c["tagline"][1]),
                palette=c["palette"], banner=c["banner"], generalSprite=general_sprite,
                general=OrderedDict(hp=600, attack=45, defense=11, speed="3.1", reach="1.5", stamina=105, skills=skills),
                succession=c["succession"], ranks=[dict(ko=a, en=b) for a, b in c["ranks"]],
                nameRules=OrderedDict(
                    given=OrderedDict(parts=c["given"], minParts=2, maxParts=2),
                    place=OrderedDict(parts=[a for a, _ in c["place_a"]], minParts=1, maxParts=1, suffixes=[b for b, _ in c["place_b"]]),
                    family=OrderedDict(parts=c["family"], minParts=1, maxParts=1),
                    familyFirst=False, separator=" "),
                units=unit_ids,
                music=OrderedDict(instruments=music, meter=meter, mood=dict(ko=mood[0], en=mood[1])),
                architecture=OrderedDict(walls=dict(ko=walls[0], en=walls[1]), roofs=dict(ko=roofs[0], en=roofs[1]),
                                         landmark=dict(ko=landmark[0], en=landmark[1]), layout=dict(ko=layout[0], en=layout[1])),
            )
            path = self.core / "cultures" / f"{key}.json"
            if path.exists():
                old = load(path)
                if "generalSprite" in old:
                    # The general's looks are drawn by hand in the culture file once it exists.
                    data["generalSprite"] = old["generalSprite"]
                data = keep_hand_fields(old, data)
            dump(path, data)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    World(pathlib.Path(args.content)).run()
    print("worldgen: done")


if __name__ == "__main__":
    main()
