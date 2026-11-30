#!/usr/bin/env python3
"""Ships the sentence transformer itself (not a distilled table) for the game's typed understanding.

The teacher of distill.py (dragonkue/multilingual-e5-small-ko-v2, Apache-2.0; base intfloat/multilingual-e5-small, MIT;
ONNX int8 from npm @jee1/memento-embedding-e5-small-ko-v2) is a 12-layer, 384-wide multilingual encoder. Almost all of its
113 MB is the word-embedding table of 250,000 pieces of a hundred languages. This keeps the pieces the game can meet
(every Hangul piece and the most common Latin pieces, as distill.py does), cuts the table down to them and renumbers
them, so the model is a third of the size and runs as before. The game tokenizes with the same Viterbi segmentation
over the kept pieces (Hanul.Shared.Sense.SenseTransformer), runs the graph with ONNX Runtime on the CPU and mean-pools.

    python3 tools/sense/transformer.py --out client/assets/sense
"""
import argparse
import os
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(__file__))
from distill import Pieces, fetch_teacher  # noqa: E402

VOCAB_MAGIC = b"HSNV"
SPECIAL = 4  # <s> <pad> </s> <unk>
PREFIX = ["▁que", "ry", ":"]


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--out", default="client/assets/sense")
    ap.add_argument("--cache", default=os.path.join(os.path.expanduser("~"), ".cache", "hanul-sense"))
    ap.add_argument("--latin", type=int, default=30000)
    args = ap.parse_args()

    import json
    import onnx
    from onnx import numpy_helper

    teacher = fetch_teacher(args.cache)
    with open(os.path.join(teacher, "tokenizer.json"), encoding="utf-8") as f:
        vocab = json.load(f)["model"]["vocab"]
    pieces = Pieces(vocab, args.latin)
    index = {p: i for i, (p, _) in enumerate(vocab)}
    # The e5 "query: " prefix, said before every sentence, must split as the teacher splits it.
    prefix = [index[p] for p in PREFIX]
    old_ids = list(range(SPECIAL)) + sorted(set(pieces.ids) | set(prefix))

    model = onnx.load(os.path.join(teacher, "onnx", "model_quantized.onnx"))
    name = "embeddings.word_embeddings.weight_quantized"
    for i, init in enumerate(model.graph.initializer):
        if init.name == name:
            table = numpy_helper.to_array(init)
            cut = numpy_helper.from_array(np.ascontiguousarray(table[old_ids]), name)
            model.graph.initializer[i].CopyFrom(cut)
            break
    else:
        raise SystemExit("word embedding table not found")
    os.makedirs(args.out, exist_ok=True)
    onnx.save(model, os.path.join(args.out, "sense.onnx"))

    with open(os.path.join(args.out, "sense.vocab"), "wb") as f:
        f.write(VOCAB_MAGIC)
        f.write(struct.pack("<ii", 1, len(old_ids)))
        for k, old in enumerate(old_ids):
            piece, score = vocab[old]
            raw = piece.encode("utf-8")
            f.write(struct.pack("<B", len(raw)))
            f.write(raw)
            f.write(struct.pack("<f", float(score) if k >= SPECIAL else 0.0))
    size = os.path.getsize(os.path.join(args.out, "sense.onnx")) / 1e6
    print(f"transformer: {len(old_ids)} of {len(vocab)} pieces kept, sense.onnx {size:.1f} MB")


if __name__ == "__main__":
    main()
