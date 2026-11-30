#!/usr/bin/env python3
"""Scores sense.bin on held-out phrasings: does the nearest intent example belong to the intent a player meant?

    python3 tools/sense/evaluate.py --sense client/assets/sense/sense.bin --content content
"""
import argparse
import glob
import json
import os
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from distill import SPACE, normalize  # noqa: E402

# (query, intent) pairs that do not appear in the intents' examples.
HELD_OUT = [
    ("주머니가 텅 비었어", "earn"), ("돈 좀 벌 데 없나", "earn"), ("먹고 살기 힘들다", "earn"), ("i need some cash", "earn"),
    ("술이나 한잔 걸치고 싶다", "drink"), ("막걸리 한 사발 하자", "drink"), ("let's grab a beer", "drink"),
    ("너무 지쳐서 좀 쉬어야겠어", "rest"), ("마음이 답답해", "rest"), ("i need a break", "rest"),
    ("칼을 더 잘 쓰고 싶어", "train"), ("무술을 연마하자", "train"), ("i want to be a better fighter", "train"),
    ("저 사람이랑 결혼하고 싶어", "romance"), ("혼인하자", "romance"), ("marry me", "romance"),
    ("새 친구를 만들자", "befriend"), ("저 사람과 이야기하고 싶어", "befriend"), ("be friends with him", "befriend"),
    ("남의 물건을 훔치고 싶다", "crime"), ("한탕 하자", "crime"), ("rob someone", "crime"),
    ("부처님께 빌자", "faith"), ("신령께 기도", "faith"), ("go pray at the shrine", "faith"),
    ("글을 읽고 싶어", "study"), ("과거 보러 가자", "study"), ("read a book", "study"),
    ("배가 너무 고파", "eat"), ("밥 한 끼", "eat"), ("food please", "eat"),
    ("졸려 죽겠다", "sleep"), ("방 하나 잡자", "sleep"), ("go to bed", "sleep"),
    ("주사위 굴리자", "gamble"), ("돈을 걸고 놀자", "gamble"), ("bet some money", "gamble"),
    ("가게를 하나 내고 싶어", "business"), ("장사 밑천으로 사업", "business"), ("open an inn", "business"),
    ("군대를 모아 쳐들어가자", "army"), ("적을 공격해", "army"), ("attack the enemy", "army"),
    ("임금님을 섬기고 싶다", "serve"), ("벼슬길에 오르자", "serve"), ("join the king", "serve"),
    ("다른 마을로 떠나자", "travel"), ("길을 떠나고 싶다", "travel"), ("go somewhere else", "travel"),
    ("보물 찾으러 가자", "explore"), ("유적 탐험", "explore"), ("adventure time", "explore"),
    ("저 녀석과 한판 붙고 싶다", "duel"), ("원수를 죽이자", "duel"), ("fight him", "duel"),
    ("유명한 사람이 되고 싶어", "fame"), ("명성을 얻자", "fame"), ("i want glory", "fame"),
    ("세상 소식 좀 듣자", "news"), ("무슨 소문 없어", "news"), ("any news", "news"),
    ("새 칼을 사고 싶어", "shop"), ("갑옷 한 벌 사자", "shop"), ("buy a new sword", "shop"),
    ("세금을 올리자", "govern"), ("나라 살림", "govern"), ("raise taxes", "govern"),
    ("동료를 더 모으자", "company"), ("부하가 필요해", "company"), ("hire a companion", "company"),
    ("미안하다고 하고 싶어", "mend"), ("화해", "mend"), ("say sorry", "mend"),
    ("의원한테 가야겠어", "heal"), ("병이 났어", "heal"), ("i'm hurt", "heal"),
    ("장원 짓자", "manor"), ("농사 짓고 싶다", "manor"), ("build a farm", "manor"),
]


def load(path):
    with open(path, "rb") as f:
        data = f.read()
    assert data[:4] == b"HSNS"
    _, dims, count = struct.unpack_from("<iii", data, 4)
    at = 16
    pieces, scores, weights, table = [], [], [], np.zeros((count, dims), dtype=np.float32)
    for k in range(count):
        n = data[at]
        at += 1
        pieces.append(data[at:at + n].decode("utf-8"))
        at += n
        s, w, sc = struct.unpack_from("<fff", data, at)
        at += 12
        scores.append(s)
        weights.append(w)
        table[k] = np.frombuffer(data, dtype=np.int8, count=dims, offset=at).astype(np.float32) * sc
        at += dims
    return pieces, np.array(scores), np.array(weights), table


class Sense:
    def __init__(self, path):
        self.pieces, self.scores, self.weights, self.table = load(path)
        self.index = {p: k for k, p in enumerate(self.pieces)}
        self.longest = max(len(p) for p in self.pieces)

    def tokenize(self, text):
        out = []
        for word in normalize(text).split():
            w = SPACE + word
            n = len(w)
            best = [(-1e30, -1, -1)] * (n + 1)
            best[0] = (0.0, -1, -1)
            for e in range(1, n + 1):
                cand = (best[e - 1][0] - 100.0, e - 1, -1)
                for s in range(max(0, e - self.longest), e):
                    k = self.index.get(w[s:e])
                    if k is not None and best[s][0] + self.scores[k] > cand[0]:
                        cand = (best[s][0] + self.scores[k], s, k)
                best[e] = cand
            e, word_out = n, []
            while e > 0:
                _, s, k = best[e]
                if k >= 0:
                    word_out.append(k)
                e = s
            out.extend(reversed(word_out))
        return out

    def embed(self, text):
        toks = self.tokenize(text)
        if not toks:
            return np.zeros(self.table.shape[1])
        v = (self.table[toks] * self.weights[toks, None]).sum(0)
        return v / (np.linalg.norm(v) + 1e-9)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--sense", default="client/assets/sense/sense.bin")
    ap.add_argument("--content", default="content")
    ap.add_argument("--verbose", action="store_true")
    args = ap.parse_args()
    sense = Sense(args.sense)
    examples, owners = [], []
    for path in sorted(glob.glob(os.path.join(args.content, "*", "intents", "*.json"))):
        with open(path, encoding="utf-8") as f:
            intent = json.load(f)
        name = intent["id"].split("/")[-1]
        for text in [intent["names"]["ko"], intent["names"]["en"]] + intent["examples"]["ko"] + intent["examples"]["en"]:
            examples.append(sense.embed(text))
            owners.append(name)
    ex = np.array(examples)
    top1 = top3 = 0
    for query, want in HELD_OUT:
        sims = ex @ sense.embed(query)
        best = {}
        for s, o in zip(sims, owners):
            best[o] = max(best.get(o, -1), s)
        ranked = sorted(best, key=lambda o: -best[o])
        top1 += ranked[0] == want
        top3 += want in ranked[:3]
        if args.verbose and ranked[0] != want:
            print(f"  {query!r}: wanted {want}, got {ranked[:3]}")
    n = len(HELD_OUT)
    print(f"top-1 {top1}/{n} ({100 * top1 / n:.0f}%), top-3 {top3}/{n} ({100 * top3 / n:.0f}%)")


if __name__ == "__main__":
    main()
