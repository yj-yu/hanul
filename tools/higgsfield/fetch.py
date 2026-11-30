#!/usr/bin/env python3
"""Brings finished Higgsfield generations into the repository and turns them into game art.

Generation itself happens through the Higgsfield MCP tools (an agent submits the prompts of a request file in
requests/ with the style suffix of its kind from style.json). Once the jobs are done, write their result URLs to a
jobs file and run this script; it downloads each picture, keeps a half-size source under tools/higgsfield/library/, runs the
post-processing of the kind, and records job id, model and prompt in the kind's manifest so every asset can be
traced and regenerated.

Jobs file (JSON):  {"batch": "peoples-2026-11-29", "jobs": [{"name": "dolme_people", "job_id": "...", "url": "https://..."}]}

Usage:  python3 tools/higgsfield/fetch.py --jobs jobs.json [--root .]
        python3 tools/higgsfield/fetch.py --reprocess --batch peoples-2026-11-29   # rerun processing on the kept sources
"""
from __future__ import annotations

import argparse
import datetime
import json
import pathlib
import subprocess
import sys
import urllib.request

from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent

# Where each kind keeps its sources and manifest, and where the client copies go.
# Sources and manifests stay inside tools/higgsfield/library so this pipeline never writes content/ (owned by
# the content and sim work); only the finished client sizes land under client/assets.
KIND_DIRS = {
    "portrait": ("tools/higgsfield/library/portraits", "client/assets/portraits", "manifest.json"),
    "keyart": ("tools/higgsfield/library/keyart", "client/assets/keyart", "manifest.json"),
    "story": ("tools/higgsfield/library/story", "client/assets/story", "manifest.json"),
    "hero": ("tools/higgsfield/library/heroes", "client/assets/portraits", "manifest.json"),
    # Concept art is reference for the painters and the pixel-art work, not shipped: no client copy.
    "concept": ("tools/higgsfield/library/cities", None, "manifest.json"),
}


def keep_import(png: pathlib.Path) -> None:
    """The client reads assets with FileAccess, so every shipped PNG needs a "keep" .import beside it (CI checks)."""
    marker = png.with_name(png.name + ".import")
    if not marker.exists():
        marker.write_text('[remap]\n\nimporter="keep"\n', encoding="utf-8")


def load_batch(name: str) -> dict:
    return json.loads((HERE / "requests" / f"{name}.json").read_text(encoding="utf-8"))


def download(url: str, target: pathlib.Path) -> Image.Image:
    with urllib.request.urlopen(url, timeout=120) as response:
        target.write_bytes(response.read())
    return Image.open(target).convert("RGB")


def process_portrait(root: pathlib.Path, src: pathlib.Path, name: str, spec: dict, source_dir: str, out_dir: str) -> None:
    subprocess.run([sys.executable, str(root / spec["tool"]), "--in", str(src), "--name", name,
                    "--native", str(spec["native"]), "--colours", str(spec["colours"]), "--sizes", spec["sizes"],
                    "--source", str(root / source_dir), "--out", str(root / out_dir)], check=True)


def process_keyart(root: pathlib.Path, src: pathlib.Path, name: str, spec: dict, source_dir: str, out_dir: str) -> None:
    """Shrinks a wide illustration to its native pixel width with box sampling and a fixed palette, plus a 2x copy."""
    picture = Image.open(src).convert("RGB")
    width = spec["native_width"]
    height = round(picture.height * width / picture.width)
    native = picture.resize((width, height), Image.Resampling.BOX)
    native = native.quantize(colors=spec["colours"], method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    native.save(root / source_dir / f"{name}.png", optimize=True)
    out = root / out_dir
    out.mkdir(parents=True, exist_ok=True)
    native.save(out / f"{name}_{width}.png", optimize=True)
    native.resize((width * 2, height * 2), Image.Resampling.NEAREST).save(out / f"{name}_{width * 2}.png", optimize=True)
    # Extra widths are sampled from the source, not the native picture, so a non-integer scale stays crisp.
    for extra in spec.get("extra_widths", []):
        sized = picture.resize((extra, round(picture.height * extra / picture.width)), Image.Resampling.BOX)
        sized = sized.quantize(colors=spec["colours"], method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
        sized.save(out / f"{name}_{extra}.png", optimize=True)
    print(f"{name}: native {width}x{height}, {spec['colours']} colours -> {out_dir}")


def process_concept(root: pathlib.Path, src: pathlib.Path, name: str, spec: dict, source_dir: str, out_dir: str) -> None:
    """Keeps a WebP preview of a concept sheet beside its source; concept art never goes into client/assets."""
    picture = Image.open(src).convert("RGB")
    width = spec["preview_width"]
    if picture.width > width:
        picture = picture.resize((width, round(picture.height * width / picture.width)), Image.Resampling.LANCZOS)
    picture.save(root / source_dir / f"{name}.webp", quality=spec["quality"], method=6)
    print(f"{name}: preview {picture.width}x{picture.height} -> {source_dir}")


def process_hero(root: pathlib.Path, src: pathlib.Path, name: str, spec: dict, source_dir: str, out_dir: str) -> None:
    """A hero gets the square portrait sizes plus a bust in the half-body frame of the procedural faces (64x80)."""
    process_portrait(root, src, name, spec, source_dir, out_dir)
    if "bust" not in spec:
        return
    bw, bh = spec["bust"]
    picture = Image.open(src).convert("RGB")
    crop_w = round(picture.height * bw / bh)
    left = (picture.width - crop_w) // 2
    bust = picture.crop((left, 0, left + crop_w, picture.height)).resize((bw, bh), Image.Resampling.BOX)
    bust = bust.quantize(colors=spec["colours"], method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    bust.save(root / out_dir / f"{name}_{bw}x{bh}.png", optimize=True)


PROCESSORS = {"portrait": process_portrait, "hero": process_hero, "keyart": process_keyart, "story": process_keyart, "concept": process_concept}


def update_manifest(root: pathlib.Path, kind: str, batch: dict, item: dict, job: dict, style: dict) -> None:
    source_dir, _, manifest_name = KIND_DIRS[kind]
    path = root / source_dir / manifest_name
    manifest = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {"version": 1, "entries": {}}
    section = "entries"
    manifest.setdefault(section, {})
    previous = manifest[section].get(item["id"], {})
    manifest[section][item["id"]] = {
        "file": f"{item['name']}." + ("webp" if kind == "concept" else "png"),
        "source": f"{item['name']}.webp" if kind == "concept" else f"src/{item['name']}_src.png",
        "generator": {
            "service": "Higgsfield MCP",
            "model": style["model"],
            "params": style["params"],
            "job_id": job["job_id"],
            "batch": batch["batch"],
            "date": job.get("date") or datetime.date.today().isoformat(),
        },
        "prompt": item["prompt"] + " " + style["suffix"],
        "version": previous.get("version", 0) + 1 if previous.get("generator", {}).get("job_id") != job["job_id"] else previous.get("version", 1),
    }
    path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--jobs", help="jobs file with name, job_id and url per finished generation")
    parser.add_argument("--batch", help="with --reprocess: the request batch to reprocess")
    parser.add_argument("--reprocess", action="store_true", help="skip downloads, reprocess the kept sources")
    parser.add_argument("--root", default=str(HERE.parent.parent))
    args = parser.parse_args()

    root = pathlib.Path(args.root).resolve()
    styles = json.loads((HERE / "style.json").read_text(encoding="utf-8"))["kinds"]
    jobs_file = json.loads(pathlib.Path(args.jobs).read_text(encoding="utf-8")) if args.jobs else {"batch": args.batch, "jobs": []}
    batch = load_batch(jobs_file["batch"])
    kind = batch["kind"]
    style = styles[kind]
    source_dir, out_dir, _ = KIND_DIRS[kind]
    (root / source_dir / "src").mkdir(parents=True, exist_ok=True)
    jobs = {job["name"]: job for job in jobs_file["jobs"]}

    for item in batch["items"]:
        src = root / source_dir / "src" / f"{item['name']}_src.png"
        if not args.reprocess:
            job = jobs.get(item["name"])
            if job is None:
                continue
            raw = root / source_dir / "src" / f"{item['name']}_raw.png"
            picture = download(job["url"], raw)
            # Keep a half-size source: enough to re-derive the native picture, a quarter of the bytes.
            if kind == "concept":
                # A concept sheet is looked at, not repainted from: the 1024-wide WebP preview is all that is kept.
                update_manifest(root, kind, batch, item, job, style)
                process_concept(root, raw, item["name"], style["process"], source_dir, out_dir)
                raw.unlink()
                continue
            picture.resize((picture.width // 2, picture.height // 2), Image.Resampling.BOX).save(src, optimize=True)
            raw.unlink()
            update_manifest(root, kind, batch, item, job, style)
        if kind == "concept":
            continue
        if src.exists():
            PROCESSORS[kind](root, src, item["name"], style["process"], source_dir, out_dir)
            for png in (root / out_dir).glob(f"{item['name']}_*.png"):
                keep_import(png)


if __name__ == "__main__":
    main()
