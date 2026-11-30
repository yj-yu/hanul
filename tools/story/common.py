import json, os
LORE, SAGA, PRO, QUESTS, CHAINS, ERAS, ENC, STORIES, LEGENDS = [], [], [], [], [], [], [], [], []
def cid(kind, x):
    return x if ":" in x else f"core:{kind}/{x}"
def loc(ko, en):
    return {"ko": ko.strip(), "en": en.strip()}
def L(name, cat, order, ko, en, sko, sen, tko, ten, known=False, cultures=(), regions=(), people=None, source=None, account_of=None, faiths=()):
    d = {"id": f"core:lore/{name}", "names": loc(ko, en), "category": cat, "summary": loc(sko, sen), "text": loc(tko, ten), "order": order}
    if source: d["source"] = loc(*source)
    if account_of: d["accountOf"] = cid("lore", account_of)
    if faiths: d["faithFamilies"] = [cid("faithfamily", f) for f in faiths]
    if known: d["known"] = True
    if cultures: d["cultures"] = [cid("culture", c) for c in cultures]
    if regions: d["regions"] = [cid("region", r) for r in regions]
    if people: d["people"] = cid("people", people)
    LORE.append(d)
def B(name, scope, act, ko, en, tko, ten, cultures=(), lore=(), quest=None, questRegion=None, gain=0, chain=None, options=(), ai=0, wait=None, scene=None, **when):
    d = {"id": f"core:saga/{name}", "names": loc(ko, en), "text": loc(tko, ten), "scope": scope, "act": act}
    if scene: d["scene"] = scene
    if chain: d["chain"] = cid("chain", chain)
    if cultures: d["cultures"] = [cid("culture", c) for c in cultures]
    w = {}
    for k, v in when.items():
        if k in ("after",): v = [cid("saga", x) for x in v]
        if k in ("holds", "reach"): v = [cid("region", x) for x in v]
        if k == "people": v = cid("people", v)
        if k == "chose": v = [{"beat": cid("saga", b), "option": o} for b, o in v]
        w[k] = v
    if w: d["when"] = w
    if lore: d["lore"] = [cid("lore", x) for x in lore]
    if quest: d["quest"] = cid("quest", quest)
    if questRegion: d["questRegion"] = cid("region", questRegion)
    if gain: d["fame"] = gain
    if options:
        d["options"] = []
        for o in options:
            e = {"names": loc(o[0], o[1]), "text": loc(o[2], o[3])}
            extra = o[4] if len(o) > 4 else {}
            for k2 in ("fame", "silver", "stress"):
                if extra.get(k2): e[k2] = extra[k2]
            if extra.get("lore"): e["lore"] = [cid("lore", x) for x in extra["lore"]]
            d["options"].append(e)
        if ai: d["ai"] = ai
        if wait: d["wait"] = wait
    SAGA.append(d)

def C(name, kind, scope, ko, en, sko, sen, default=True, scene=None):
    d = {"id": f"core:chain/{name}", "names": loc(ko, en), "summary": loc(sko, sen), "kind": kind, "scope": scope}
    if scene: d["scene"] = scene
    if not default: d["default"] = False
    CHAINS.append(d)

def E(name, order, year, ko, en, sko, sen, lore=(), quiet=()):
    d = {"id": f"core:era/{name}", "names": loc(ko, en), "summary": loc(sko, sen), "year": year, "order": order}
    if lore: d["lore"] = [cid("lore", x) for x in lore]
    if quiet: d["quiet"] = [cid("chain", x) for x in quiet]
    ERAS.append(d)
def Q(name, kind, ko, en, tko, ten, days=30, silver=60, fame=6, merit=10, men=0):
    d = {"id": f"core:quest/{name}", "names": loc(ko, en), "text": loc(tko, ten), "kind": kind, "weight": 1, "days": days,
         "rewardSilver": silver, "rewardFame": fame, "merit": merit, "story": True}
    if men: d["needsMen"] = men
    QUESTS.append(d)
def P(name, scope, order, ko, en, panels, cultures=()):
    d = {"id": f"core:prologue/{name}", "names": loc(ko, en), "scope": scope, "order": order, "panels": []}
    if cultures: d["cultures"] = [cid("culture", c) for c in cultures]
    for p in panels:
        scene, tko, ten = p[0], p[1], p[2]
        e = {"scene": scene, "text": loc(tko, ten)}
        if len(p) > 3: e["caption"] = loc(p[3], p[4])
        d["panels"].append(e)
    PRO.append(d)
def write(root):
    for folder, items in (("lore", LORE), ("saga", SAGA), ("prologues", PRO), ("quests", QUESTS), ("chains", CHAINS), ("eras", ERAS), ("encounters", ENC), ("stories", STORIES), ("legends", LEGENDS)):
        os.makedirs(os.path.join(root, folder), exist_ok=True)
        for d in items:
            name = d["id"].split("/")[1]
            with open(os.path.join(root, folder, name + ".json"), "w", encoding="utf-8") as f:
                json.dump(d, f, ensure_ascii=False, indent=2); f.write("\n")
