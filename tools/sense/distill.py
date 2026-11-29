#!/usr/bin/env python3
"""Distils a small multilingual sentence-embedding model into the static word table the game ships (sense.bin).

The game cannot carry a transformer (and its native runtime) to every player's machine, so it carries a static
embedding instead, in the way of Model2Vec / tokenlearn: every sub-word piece of the teacher's vocabulary gets one
vector, and a sentence is the weighted mean of its pieces. The table is first seeded by running each piece through the
teacher alone, then fitted (ridge least squares) so that the mean of a sentence's pieces lands where the teacher puts
the whole sentence, over a corpus of every Korean and English line of the game's content and UI. Only Hangul pieces and
the 30,000 most common Latin pieces are kept, the vectors are reduced to 256 dimensions by PCA and stored as int8.

Teacher: dragonkue/multilingual-e5-small-ko-v2 (Apache-2.0; fine-tuned from intfloat/multilingual-e5-small, MIT), as
packaged on npm by @jee1/memento-embedding-e5-small-ko-v2 (ONNX, int8). Needs: onnxruntime tokenizers numpy scipy.

    python3 tools/sense/distill.py --content content --out client/assets/sense/sense.bin
"""
import argparse
import re
import csv
import glob
import io
import json
import os
import struct
import tarfile
import unicodedata
import urllib.request

import numpy as np

PACKAGE = "https://registry.npmjs.org/@jee1/memento-embedding-e5-small-ko-v2/-/memento-embedding-e5-small-ko-v2-1.0.0.tgz"
MAGIC = b"HSNS"
VERSION = 1
SPACE = "▁"


def fetch_teacher(cache):
    folder = os.path.join(cache, "package", "multilingual-e5-small-ko-v2")
    if os.path.exists(os.path.join(folder, "onnx", "model_quantized.onnx")):
        return folder
    os.makedirs(cache, exist_ok=True)
    print("downloading teacher from npm ...")
    data = urllib.request.urlopen(PACKAGE).read()
    with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as tar:
        tar.extractall(cache, filter="data")
    return folder


def piece_kind(piece):
    s = piece.replace(SPACE, "")
    if not s:
        return "L"
    hangul = False
    for c in s:
        o = ord(c)
        if 0xAC00 <= o <= 0xD7A3 or 0x1100 <= o <= 0x11FF or 0x3130 <= o <= 0x318F:
            hangul = True
        elif not (c.isascii() and (c.isalnum() or c in "'-.,!?")):
            return None
    return "H" if hangul else "L"


class Pieces:
    """The kept pieces and the Viterbi segmentation the game's C# tokenizer repeats exactly."""

    def __init__(self, vocab, latin):
        hangul = [i for i, (p, _) in enumerate(vocab) if i > 3 and piece_kind(p) == "H"]
        lat = sorted((i for i, (p, _) in enumerate(vocab) if i > 3 and piece_kind(p) == "L"), key=lambda i: -vocab[i][1])[:latin]
        self.ids = sorted(hangul + lat)
        self.pieces = [vocab[i][0] for i in self.ids]
        self.scores = np.array([vocab[i][1] for i in self.ids], dtype=np.float32)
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
                    if k is not None:
                        sc = best[s][0] + float(self.scores[k])
                        if sc > cand[0]:
                            cand = (sc, s, k)
                best[e] = cand
            e = n
            word_out = []
            while e > 0:
                _, s, k = best[e]
                if k >= 0:
                    word_out.append(k)
                e = s
            out.extend(reversed(word_out))
        return out


def normalize(text):
    text = unicodedata.normalize("NFKC", text).lower()
    return "".join(c if (c.isalnum() or c in "'-") else " " for c in text)


def corpus(content, ui_csv, extra=()):
    lines = set()
    for path in extra:
        with open(path, encoding="utf-8") as f:
            for raw in f:
                raw = re.sub(r"[`*#|>\[\]()_]", " ", raw)
                for sentence in re.split(r"(?<=[.!?다요])\s+", raw):
                    lines.add(sentence.strip())

    def walk(node):
        if isinstance(node, dict):
            for key, value in node.items():
                if key in ("ko", "en"):
                    if isinstance(value, str):
                        lines.add(value)
                    elif isinstance(value, list):
                        lines.update(v for v in value if isinstance(v, str))
                else:
                    walk(value)
        elif isinstance(node, list):
            for value in node:
                walk(value)

    for path in sorted(glob.glob(os.path.join(content, "**", "*.json"), recursive=True)):
        if "/schema/" in path.replace("\\", "/") or "/sprites/" in path.replace("\\", "/"):
            continue
        with open(path, encoding="utf-8") as f:
            walk(json.load(f))
    if ui_csv and os.path.exists(ui_csv):
        with open(ui_csv, encoding="utf-8") as f:
            for row in csv.reader(f):
                lines.update(cell for cell in row[:2] if cell)
    cleaned = set()
    for line in lines:
        for token, word in (("{other}", "상대"), ("{a}", "그"), ("{b}", "그녀"), ("{region}", "고을"), ("{faction}", "나라")):
            line = line.replace(token, word)
        line = " ".join(line.replace("\\n", " ").split())
        if 2 <= len(line) <= 160 and "{" not in line:
            cleaned.add(line)
    return sorted(cleaned)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--content", default="content")
    ap.add_argument("--ui", default="client/assets/i18n/ui.csv")
    ap.add_argument("--out", default="client/assets/sense/sense.bin")
    ap.add_argument("--cache", default=os.path.join(os.path.expanduser("~"), ".cache", "hanul-sense"))
    ap.add_argument("--dims", type=int, default=256)
    ap.add_argument("--latin", type=int, default=30000)
    ap.add_argument("--ridge", type=float, default=0.01)
    ap.add_argument("--extra", nargs="*", default=sorted(glob.glob("docs/*.md")), help="more prose for the corpus")
    args = ap.parse_args()

    import onnxruntime as ort
    from scipy.sparse import csr_matrix, identity
    from scipy.sparse.linalg import cg
    from tokenizers import Tokenizer

    teacher = fetch_teacher(args.cache)
    with open(os.path.join(teacher, "tokenizer.json"), encoding="utf-8") as f:
        vocab = json.load(f)["model"]["vocab"]
    pieces = Pieces(vocab, args.latin)
    print(f"{len(pieces.ids)} pieces kept")
    options = ort.SessionOptions()
    options.intra_op_num_threads = os.cpu_count() or 4
    session = ort.InferenceSession(os.path.join(teacher, "onnx", "model_quantized.onnx"), options)
    tok = Tokenizer.from_file(os.path.join(teacher, "tokenizer.json"))

    def run(ids, mask):
        return session.run(None, {"input_ids": ids, "attention_mask": mask, "token_type_ids": np.zeros_like(ids)})[0]

    # Seed: each piece alone, between <s> and </s>.
    seed = []
    for i in range(0, len(pieces.ids), 1024):
        batch = np.array([[0, x, 2] for x in pieces.ids[i:i + 1024]], dtype=np.int64)
        seed.append(run(batch, np.ones_like(batch))[:, 1])
    seed = np.concatenate(seed)

    # Targets: the teacher's sentence embeddings of the corpus (symmetric "query: " prefix).
    lines = corpus(args.content, args.ui, args.extra)
    print(f"{len(lines)} corpus lines")
    targets = []
    for i in range(0, len(lines), 128):
        enc = tok.encode_batch(["query: " + s for s in lines[i:i + 128]])
        width = max(len(e.ids) for e in enc)
        ids = np.array([e.ids + [1] * (width - len(e.ids)) for e in enc], dtype=np.int64)
        mask = np.array([[1] * len(e.ids) + [0] * (width - len(e.ids)) for e in enc], dtype=np.int64)
        h = run(ids, mask)
        v = (h * mask[..., None]).sum(1) / mask.sum(1, keepdims=True)
        targets.append(v / np.linalg.norm(v, axis=1, keepdims=True))
    targets = np.concatenate(targets)

    # PCA on the teacher's sentence space, applied to both.
    mean = targets.mean(0)
    _, _, vt = np.linalg.svd(targets - mean, full_matrices=False)
    basis = vt[: args.dims].T
    y = (targets - mean) @ basis
    e0 = (seed - seed.mean(0)) @ basis
    e0 *= np.linalg.norm(y, axis=1).mean() / np.linalg.norm(e0, axis=1).mean()

    # Piece weights (smooth inverse frequency from the unigram log-probabilities).
    weights = (1e-3 / (1e-3 + np.exp(pieces.scores))).astype(np.float32)

    rows, cols, vals = [], [], []
    for r, line in enumerate(lines):
        toks = pieces.tokenize(line)
        if not toks:
            continue
        total = float(sum(weights[t] for t in toks))
        for t in toks:
            rows.append(r)
            cols.append(t)
            vals.append(weights[t] / total)
    a = csr_matrix((vals, (rows, cols)), shape=(len(lines), len(pieces.ids)))
    used = np.asarray(a.getnnz(axis=0)).ravel() > 0
    print(f"{used.sum()} pieces seen in the corpus")
    lam = args.ridge
    ata = (a.T @ a + lam * identity(len(pieces.ids))).tocsr()
    rhs = a.T @ y + lam * e0
    table = np.zeros_like(e0)
    for d in range(args.dims):
        table[:, d], _ = cg(ata, rhs[:, d], x0=e0[:, d], maxiter=200)

    scale = np.abs(table).max(axis=1) / 127.0
    scale[scale == 0] = 1.0
    q = np.clip(np.round(table / scale[:, None]), -127, 127).astype(np.int8)

    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    with open(args.out, "wb") as f:
        f.write(MAGIC)
        f.write(struct.pack("<iii", VERSION, args.dims, len(pieces.ids)))
        for k, piece in enumerate(pieces.pieces):
            raw = piece.encode("utf-8")
            f.write(struct.pack("<B", len(raw)))
            f.write(raw)
            f.write(struct.pack("<fff", float(pieces.scores[k]), float(weights[k]), float(scale[k])))
            f.write(q[k].tobytes())
    print(f"wrote {args.out} ({os.path.getsize(args.out) // 1024} KiB)")


if __name__ == "__main__":
    main()
