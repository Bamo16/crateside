"""Rebuilds the demo's recorded data from the maintainer's real ledger (ADR 0074).

    uv run --no-project python scripts/refresh_demo_data.py

Reads %LOCALAPPDATA%\\crateside\\ledger.db with sqlite mode=ro, never writes to it, and rewrites
demo/Crateside.Demo/verdicts.json (the latest run of every judged demo song, all evidence fields, its real judged date),
readings.json (familiarity numbers, genre labels and the person's answers) and the genre of library.json.
The demo's own constructions (stages, hours, loudness, auto warp fates, the showcase song) stay in the code and in library.json.

A demo song is tied to its real track by crateside's key for it (scripts/screenshot-keys.json), never by title: the song's
newest run whose source URL carries that key. Refresh before every retake of the README's screenshots.
"""

import json
import os
import re
import sqlite3
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DEMO = ROOT / "demo" / "Crateside.Demo"
KEYS = ROOT / "scripts" / "screenshot-keys.json"
LEDGER = Path(os.environ.get("LOCALAPPDATA", "")) / "crateside" / "ledger.db"
HAS_VERDICT = {"JudgedInLine", "Separating", "Parked", "ReadyToWarp", "ReadyToMove", "Library"}
# What the demo must not carry: a drive path, a profile folder, a machine name.
LEAK = re.compile(r"(?<![A-Za-z])[A-Za-z]:\\|(?<![A-Za-z])[A-Za-z]:/(?!/)|Users[\\/]|AppData|\\\\\\\\|Bamo", re.IGNORECASE)


def rows(db: sqlite3.Connection, sql: str, *args) -> list[dict]:
    cursor = db.execute(sql, args)
    names = [column[0] for column in cursor.description]
    return [dict(zip(names, row)) for row in cursor.fetchall()]


def demo_songs() -> list[dict]:
    """Every demo song with its stage: library.json, then the songs still in flight, which DemoCast.cs writes out."""
    songs = [
        {"videoId": s["videoId"], "artist": s["artist"], "title": s["title"], "stage": s["stage"]}
        for s in json.loads((DEMO / "library.json").read_text(encoding="utf-8"))
    ]
    cast = (DEMO / "DemoCast.cs").read_text(encoding="utf-8")
    pattern = r'new\(\s*"(DemoTrack\d+)",\s*"([^"]+)",\s*"([^"]+)",\s*DemoStage\.(\w+)'

    return songs + [{"videoId": v, "artist": a, "title": t, "stage": s} for v, a, t, s in re.findall(pattern, cast)]


def without_input(value):
    """The evidence less every `input` (the audio file's path), at any depth: each window's own evidence names one too."""
    if isinstance(value, dict):
        return {k: without_input(v) for k, v in value.items() if k != "input"}

    if isinstance(value, list):
        return [without_input(v) for v in value]

    return value


def verdict_of(db: sqlite3.Connection, run: dict, artist: str, title: str) -> dict:
    evidence = without_input(json.loads(run["Evidence"])) if run["Evidence"] else {}
    sources = rows(db, "select * from Sources where RunId = ? order by Position", run["Id"])

    return {
        "artist": artist,
        "title": title,
        "confidence": run["Confidence"],
        "recordedAt": run["RecordedAt"],
        "hasVocals": None if run["HasVocals"] is None else bool(run["HasVocals"]),
        "inputKind": run["InputKind"],
        "decidedBy": run["DecidedBy"],
        "direction": run["Direction"],
        "lookups": run["Lookups"],
        "tonic": run["Tonic"],
        "mode": run["Mode"],
        "mixed": bool(run["Mixed"]),
        "reasoning": run["Reasoning"],
        "tonicCheck": run["TonicCheck"],
        "withheldReasoning": run["WithheldReasoning"],
        "sections": [
            {"label": s["Label"], "tonic": s["Tonic"], "mode": s["Mode"], "start": s["Start"]}
            for s in rows(db, "select * from Sections where RunId = ? order by Position", run["Id"])
        ],
        "sources": [
            {
                "url": s["Url"],
                "via": s["Via"],
                "kind": s["Kind"],
                "states": s["States"],
                "statesKey": s["StatesKey"],
                "statesMode": s["StatesMode"],
                "note": s["Note"],
                "sections": json.loads(s["Sections"]) if s["Sections"] else None,
            }
            for s in sources
        ],
        "candidates": [
            {"key": c["Key"], "why": c["Why"]}
            for c in rows(db, "select * from Candidates where RunId = ? order by Position", run["Id"])
        ],
        "evidence": evidence,
    }


def reading_of(db: sqlite3.Connection, song: str) -> dict | None:
    genre = next(iter(rows(db, "select * from Genres where Song = ?", song)), None)
    familiarity = next(iter(rows(db, "select * from Familiarities where Song = ?", song)), None)

    if genre is None or familiarity is None:
        return None

    return {
        "listeners": familiarity["Listeners"],
        "pageviews": familiarity["Pageviews"],
        "wikidataItem": familiarity["WikidataItem"],
        "heard": json.loads(genre["Heard"]),
        "recordingMbid": genre["RecordingMbid"],
        "mine": json.loads(genre["Mine"]),
        "genreTagged": json.loads(genre["Tagged"]),
        "settled": familiarity["Settled"],
        "familiarityTagged": json.loads(familiarity["Tagged"] or "[]"),
    }


def main() -> None:
    if not LEDGER.exists():
        sys.exit(f"No ledger at {LEDGER}; this script reads the maintainer's own.")

    db = sqlite3.connect(f"file:{LEDGER.as_posix()}?mode=ro", uri=True)
    keys = json.loads(KEYS.read_text(encoding="utf-8"))
    verdicts, readings, genre_of, missing = [], {}, {}, []

    for song in demo_songs():
        key = keys.get(song["videoId"])
        runs = rows(db, "select * from Runs where SourceUrl like ? order by Id desc limit 1", f"%{key}%") if key else []

        if not runs:
            if song["stage"] in HAS_VERDICT:
                missing.append(song["videoId"])
            continue

        run = runs[0]

        if song["stage"] in HAS_VERDICT:
            verdicts.append(verdict_of(db, run, song["artist"], song["title"]))

        if reading := reading_of(db, run["Song"]):
            readings[song["videoId"]] = reading
            labels = [g for g in [*reading["mine"], *reading["genreTagged"]] if g]

            if labels:
                genre_of[song["videoId"]] = labels[0]

    if missing:
        sys.exit(f"No real run for {missing}: fix screenshot-keys.json.")

    library = json.loads((DEMO / "library.json").read_text(encoding="utf-8"))

    for song in library:
        for stale in ("listeners", "pageviews", "heard", "familiarity"):
            song.pop(stale, None)

        if song["videoId"] in genre_of:
            song["genre"] = genre_of[song["videoId"]]

    outputs = {"verdicts.json": verdicts, "readings.json": readings, "library.json": library}
    texts = {name: json.dumps(data, indent=1, ensure_ascii=False) + "\n" for name, data in outputs.items()}

    if leaks := sorted({m.group(0) for text in texts.values() for m in LEAK.finditer(text)}):
        sys.exit(f"The output holds what looks like a path or a profile name: {leaks}. Nothing was written.")

    for name, text in texts.items():
        (DEMO / name).write_text(text, encoding="utf-8", newline="\n")

    print(f"{len(verdicts)} verdicts, {len(readings)} readings, {len(library)} library songs")


if __name__ == "__main__":
    main()
