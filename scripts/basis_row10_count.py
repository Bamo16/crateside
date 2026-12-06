"""How often brief 31's call 3 basis occurs, and how often it is right (#214).

    uv run --no-project python scripts/basis_row10_count.py [--ledger PATH]

The basis: no page, keydetect and exactly one backer (madmom or Essentia) name one key, the third
reading dissents or is missing, no confident madmom dissent (row 10), keydetect's r below 0.80.
It is judged on the detectors' readings alone, not on any verdict's key. Truth is the trusted key
of keydetect-harness report 21: the counted (gold or silver) pages all state one key. Sample
Staging is left out. Read-only; no judging.
"""

import argparse
import json
import sqlite3
import sys
from collections import Counter

import verdict_basis as vb


def trusted_key(v):
    keys = set()
    for p in v.pages.values():
        if p.tier == "bronze":
            continue
        parsed = [k for k in (vb.parse_key(k) for k in p.keys) if k]
        if parsed:
            keys.add(parsed[0])
    return keys.pop() if len(keys) == 1 else None


def staging_only():
    try:
        entries = json.loads(vb.SOURCE_INDEX.read_text(encoding="utf-8"))
    except (OSError, json.JSONDecodeError):
        return set()
    paths = {}
    for e in entries:
        paths.setdefault(e.get("videoId"), []).append((e.get("path") or "").lower())
    return {vid for vid, ps in paths.items() if ps and all("staging" in p for p in ps)}


def classify(ev):
    """('basis', keydetect's key, r), or (None, ...) when the readings are not the basis."""
    alg = (ev or {}).get("algorithms") or {}
    kd_raw = alg.get("ffmpeg_keydetect") or {}
    kd = vb.parse_key(kd_raw.get("key"))
    if kd is None:
        return None, None, None
    r = kd_raw.get("r") or 0
    mm_raw = alg.get("madmom") or {}
    mm = vb.parse_key(mm_raw.get("key"))
    es = vb.parse_key((alg.get("essentia_edma") or {}).get("key"))
    if (mm == kd) + (es == kd) != 1:
        return None, kd, r
    confident = mm is not None and mm != kd and (mm_raw.get("confidence") or 0) >= vb.CONFIDENT_MADMOM
    return (None if confident else "basis"), kd, r


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser()
    ap.add_argument("--ledger", default=str(vb.LEDGER))
    args = ap.parse_args()
    verdicts, _, _ = vb.load(args.ledger)
    db = sqlite3.connect(f"file:{args.ledger}?mode=ro", uri=True)
    staging = staging_only()
    tally = Counter()
    for v in verdicts:
        if v.track_key in staging:
            continue
        ev = db.execute("select Evidence from Runs where Id = ?", (v.run_id,)).fetchone()[0]
        truth = trusted_key(v)
        what, kd, r = classify(json.loads(ev) if ev else None)
        scope = "trusted" if truth else "other"
        if what != "basis":
            tally[(scope, "none", "-")] += 1
            continue
        band = "r<0.80" if r < 0.80 else "r>=0.80"
        outcome = "unknown" if truth is None else ("right" if kd == truth else "wrong")
        tally[(scope, band, outcome)] += 1
    print(f"non-staging latest verdicts: {sum(tally.values())}; with a trusted key: "
          f"{sum(c for k, c in tally.items() if k[0] == 'trusted')}")
    for scope in ("trusted", "other"):
        for band in ("r<0.80", "r>=0.80"):
            parts = {o: tally[(scope, band, o)] for o in ("right", "wrong", "unknown")}
            print(f"{scope:8} {band:8} occurs {sum(parts.values()):3}  {parts}")


if __name__ == "__main__":
    main()
