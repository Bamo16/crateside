"""Counts what brief 31's basis would do to the ledger's latest verdicts (#214).

    uv run --no-project python scripts/verdict_basis.py [--ledger PATH] [--refresh FILE]
        [--working-set] [--targets FILE] [--review FILE]

Implements the brief's basis (docs/design/briefs/31-verdict-basis.md, "The basis" and "The
calculation") over the latest run of each song and prints today's confidence against the
calculated one. "Below the line" is a verdict tagged today (HIGH or MEDIUM) that the calculation
puts at LOW.

The baseline uses only what the ledger holds: each run's sources, its kept lookups and the
person's page choices. Two extras can be added, each counted only beside the baseline:
  --refresh FILE   the pages scripts/page_refresh.cs fetched again (JSON Lines)
  --working-set    the pages an earlier lookup kept in the working set (sources.json)
--targets writes page_refresh.cs's input for the verdicts below the line, and --review writes
the maintainer's review list of those still below it with every extra counted.

Read-only: the ledger is opened with mode=ro and nothing is fetched.
"""

import argparse
import json
import os
import re
import sqlite3
import sys
from collections import Counter
from dataclasses import dataclass, field
from pathlib import Path

LOCAL = Path(os.environ.get("LOCALAPPDATA", Path.home() / ".local" / "share")) / "crateside"
LEDGER = LOCAL / "ledger.db"
WORKING = LOCAL / "working"
SOURCE_INDEX = LOCAL / "source-index.json"

PITCH = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}
NAMES = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"]
MINOR_MODES = {"minor", "min", "m", "aeolian", "dorian", "phrygian", "locrian"}
MAJOR_MODES = {"major", "maj", "", "ionian", "lydian", "mixolydian"}
KEY = re.compile(r"^\s*([A-Ga-g])([#♯b♭]?)\s*([A-Za-z]*)")
DETECTORS = {"ffmpeg_keydetect": "keydetect", "madmom": "madmom", "essentia_edma": "Essentia"}
CONFIDENT_MADMOM = 0.80
FIRM_KEYDETECT = 0.80  # Bamo's call 3, 2026-12-03: keydetect and one backer below this, no page: LOW
TAGGED = {"HIGH", "MEDIUM"}


def parse_key(text):
    """'Eb major', 'C# dorian', 'F#m' or 'Eb' as (pitch class, major|minor), else None."""
    if not text or not (m := KEY.match(text)):
        return None
    note, accidental, mode = m.groups()
    pc = PITCH[note.upper()] + {"#": 1, "♯": 1, "b": -1, "♭": -1}.get(accidental, 0)
    mode = mode.lower()
    if mode in MINOR_MODES:
        return (pc % 12, "minor")
    if mode in MAJOR_MODES or mode.startswith("maj"):
        return (pc % 12, "major")
    return None


def spell(key):
    return f"{NAMES[key[0]]} {key[1]}" if key else "?"


def norm_url(url):
    return (url or "").strip().lower().rstrip("/").replace("http://", "https://")


def site_of(url):
    u = norm_url(url)
    if "hooktheory.com" in u:
        return "Hooktheory"
    if "musicnotes.com" in u:
        return "Musicnotes"
    if "ultimate-guitar.com" in u:
        return "Ultimate Guitar"
    return None


@dataclass
class Page:
    url: str
    site: str | None
    kind: str | None  # Authoritative / Corroborating for a recorded source, None for a lookup's
    keys: list = field(default_factory=list)
    contributors: int | None = None
    published_key: bool = False
    origin: str = "ledger"  # ledger, refresh, working set

    @property
    def tier(self):
        if self.site == "Hooktheory":
            return "gold" if (self.contributors or 0) >= 3 else "silver"
        if self.site == "Musicnotes":
            if self.kind == "Authoritative" or (self.kind is None and self.published_key):
                return "gold"
            return "bronze"
        if self.site == "Ultimate Guitar":
            return "bronze"
        return "silver" if self.kind == "Authoritative" else "bronze"

    def stance(self, verdict):
        parsed = [k for k in (parse_key(k) for k in self.keys) if k]
        if not parsed:
            return None
        return "agrees" if verdict in parsed else "states " + spell(parsed[0])

    def label(self):
        who = self.site or re.sub(r"^https?://(www\.)?", "", self.url).split("/")[0]
        if self.site == "Hooktheory":
            n = self.contributors
            who += f", {n} contributor{'s' if n != 1 else ''}" if n else ", contributors unknown"
        return who


@dataclass
class Verdict:
    run_id: int
    track_key: str
    song: str
    artist: str
    title: str
    recorded: str
    decided_by: str
    key: tuple | None
    readings: dict  # name -> (key, confidence) or None
    pages: dict  # norm url -> Page
    recorded_at: str = ""


def track_key_of(source_url):
    if not source_url:
        return None
    if m := re.search(r"(?:v=|youtu\.be/)([\w-]{11})", source_url):
        return m.group(1)
    if source_url.startswith("track:"):
        return source_url[len("track:"):]
    return None


def page_from_lookup(page, origin):
    tab = page.get("tab") or {}
    keys = [k.get("key") for k in page.get("keys") or []]
    return Page(
        url=page.get("url", ""),
        site=page.get("site") or site_of(page.get("url")),
        kind=None,
        keys=keys,
        contributors=len(tab["contributors"]) if tab.get("contributors") is not None else None,
        published_key=any((k.get("section") or "") == "Original Published Key" for k in page.get("keys") or []),
        origin=origin,
    )


def lookup_pages(lookups, origin):
    """Found pages of a list of site lookups, less what the person rejected there."""
    found = []
    for site in lookups or []:
        if site.get("status") != "Found":
            continue
        found.extend(page_from_lookup(p, origin) for p in site.get("pages") or [])
    return found


def merge(pages, page):
    """Adds a page, or fills what an already held page lacks (contributors, section keys)."""
    url = norm_url(page.url)
    held = pages.get(url)
    if held is None:
        pages[url] = page
        return True
    if page.contributors is not None and (held.contributors or 0) < page.contributors:
        held.contributors = page.contributors
    for k in page.keys:
        if k not in held.keys:
            held.keys.append(k)
    return False


def load(ledger):
    db = sqlite3.connect(f"file:{ledger}?mode=ro", uri=True)
    rows = db.execute(
        """select r.Id, r.Song, r.Artist, r.Title, r.SourceUrl, r.Confidence, r.DecidedBy,
                  r.Tonic, r.Mode, r.Evidence, r.Lookups, r.RecordedAt
           from Runs r join (select Song, max(Id) m from Runs group by Song) l on r.Id = l.m"""
    ).fetchall()
    sources = {}
    for run_id, url, kind, states, states_key in db.execute(
        "select RunId, Url, Kind, States, StatesKey from Sources"
    ):
        sources.setdefault(run_id, []).append((url, kind, states, states_key))
    choices = {}
    tables = {r[0] for r in db.execute("select name from sqlite_master where type='table'")}
    if "PageChoices" in tables:
        for track, url, kind, page in db.execute(
            "select TrackKey, Url, Kind, Page from PageChoices where UndoneAt is null"
        ):
            choices.setdefault(track, []).append((url, kind, page))
    removals = {}
    if "SourceRemovals" in tables:
        for track, source in db.execute("select TrackKey, Source from SourceRemovals where UndoneAt is null"):
            removals.setdefault(track, set()).add(norm_url(source))

    verdicts = []
    for run_id, song, artist, title, url, conf, by, tonic, mode, ev, lk, at in rows:
        track = track_key_of(url) or song
        key = parse_key(f"{tonic} {mode}") if tonic and mode else None
        try:
            algorithms = (json.loads(ev) if ev else {}).get("algorithms") or {}
        except json.JSONDecodeError:
            algorithms = {}
        readings = {}
        for name, label in DETECTORS.items():
            reading = algorithms.get(name) or {}
            read = parse_key(reading.get("key"))
            confidence = reading.get("confidence", reading.get("r"))
            readings[label] = (read, confidence) if read else None

        pages = {}
        lookups = json.loads(lk) if lk else []
        from_lookups = {norm_url(p.url): p for p in lookup_pages(lookups, "ledger")}
        for src_url, kind, states, states_key in sources.get(run_id, []):
            if kind not in ("Authoritative", "Corroborating") or not src_url:
                continue
            page = Page(src_url, site_of(src_url), kind, [states_key or states])
            if (seen := from_lookups.get(norm_url(src_url))) is not None:
                page.contributors = seen.contributors
                page.keys += seen.keys
            merge(pages, page)
        rejected = removals.get(track, set())
        for c_url, c_kind, c_page in choices.get(track, []):
            if c_kind == "Rejected":
                rejected.add(norm_url(c_url))
        for page in from_lookups.values():
            merge(pages, page)
        for c_url, c_kind, c_page in choices.get(track, []):
            if c_kind != "Rejected" and c_page:
                merge(pages, page_from_lookup(json.loads(c_page), "ledger"))
        for url_ in rejected:
            pages.pop(url_, None)

        verdicts.append(
            Verdict(run_id, track, song, artist or "", title or "", (conf or "").upper(), by or "",
                    key, readings, pages, at or "")
        )
    return verdicts, choices, removals


def add_extra(verdicts, extra, origin, choices, removals):
    """Adds pages from extra lookups by track key; returns the track keys a new page reached."""
    reached = set()
    for v in verdicts:
        found = extra.get(v.track_key)
        if not found:
            continue
        rejected = set(removals.get(v.track_key, set()))
        rejected |= {norm_url(u) for u, k, _ in choices.get(v.track_key, []) if k == "Rejected"}
        for page in found:
            if norm_url(page.url) in rejected:
                continue
            page.origin = origin
            if merge(v.pages, page):
                reached.add(v.track_key)
    return reached


def read_refresh(path):
    extra = {}
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        if not line.strip():
            continue
        entry = json.loads(line)
        pages = lookup_pages(entry.get("lookups"), "refresh")
        pages += [page_from_lookup(p, "refresh") for p in entry.get("cited") or []]
        extra[entry["trackKey"]] = pages
    return extra


def read_working_set():
    extra = {}
    for sources in WORKING.glob("*/sources.json"):
        try:
            lookups = json.loads(sources.read_text(encoding="utf-8"))
        except (OSError, json.JSONDecodeError):
            continue
        extra[sources.parent.name] = lookup_pages(lookups, "working set")
    return extra


def basis(v):
    """The brief's calculation: (row, confidence, counted pages, detector stances)."""
    stances = {}
    for name, reading in v.readings.items():
        if reading is None:
            stances[name] = ("unread", None, None)
        else:
            stances[name] = ("agrees" if reading[0] == v.key else "dissents", reading[0], reading[1])
    if v.recorded == "WITHHELD" or v.key is None:
        return "—", "WITHHELD", [], stances
    if v.decided_by == "Person":
        return 1, "HIGH", [], stances

    counted = []
    for p in v.pages.values():
        if p.tier != "bronze" and (s := p.stance(v.key)):
            counted.append((p, s))
    agree = [p for p, s in counted if s == "agrees"]
    dissent = [p for p, s in counted if s != "agrees"]
    nd = sum(1 for s in stances.values() if s[0] == "agrees")
    gold_agree = sum(1 for p in agree if p.tier == "gold")
    gold_dissent = sum(1 for p in dissent if p.tier == "gold")

    if counted:
        if not dissent:
            if gold_agree >= 2:
                return 2, "HIGH", counted, stances
            if nd >= 2:
                return 3, "HIGH", counted, stances
            if nd == 1:
                return 4, "MEDIUM", counted, stances
            if gold_agree >= 1 or len(agree) >= 2:
                return 5, "MEDIUM", counted, stances
            return 6, "LOW", counted, stances
        if nd >= 2 or gold_agree > gold_dissent:
            return 7, "MEDIUM", counted, stances
        return 8, "LOW", counted, stances

    kd, mm, ed = (stances[n][0] == "agrees" for n in ("keydetect", "madmom", "Essentia"))
    if kd and mm and ed:
        return 9, "MEDIUM", counted, stances
    if kd and (mm or ed):
        madmom = stances["madmom"]
        if madmom[0] == "dissents" and (madmom[2] or 0) >= CONFIDENT_MADMOM:
            return 11, "LOW", counted, stances
        if (stances["keydetect"][2] or 0) < FIRM_KEYDETECT:
            return 11, "LOW", counted, stances
        return 10, "MEDIUM", counted, stances
    if mm and ed:
        return 12, "LOW", counted, stances
    return 13, "LOW", counted, stances


def over_a_dissent(v, counted, stances):
    if v.decided_by != "Judge":
        return False
    nd = sum(1 for s in stances.values() if s[0] == "agrees")
    madmom = stances["madmom"]
    confident = madmom[0] == "dissents" and (madmom[2] or 0) >= CONFIDENT_MADMOM
    return nd < 2 or confident or any(s != "agrees" for _, s in counted)


def basis_line(v, counted, stances):
    parts = []
    shown = [f"{p.label()} ({p.tier}, {'agrees' if s == 'agrees' else s})" for p, s in counted]
    bronze = [p for p in v.pages.values() if p.tier == "bronze" and p.stance(v.key)]
    if shown:
        parts.append("; ".join(shown))
    else:
        parts.append("no page found" if not bronze else "no counted page")
    if bronze:
        parts.append("bronze, not counted: " + ", ".join(f"{p.label()} {p.stance(v.key)}" for p in bronze))
    agree = [n for n, s in stances.items() if s[0] == "agrees"]
    dissent = [f"{n} {spell(s[1])}" + (f" {s[2]:.2f}" if s[2] is not None else "") for n, s in stances.items() if s[0] == "dissents"]
    unread = [n for n, s in stances.items() if s[0] == "unread"]
    det = (" + ".join(agree) + (" agrees" if len(agree) == 1 else " agree")) if agree else "no detector agrees"
    if dissent:
        det += "; dissent: " + ", ".join(dissent)
    if unread:
        det += "; unread: " + ", ".join(unread)
    parts.append(det)
    if over_a_dissent(v, counted, stances):
        parts.append("judge, over a dissent")
    return ". ".join(parts)


def source_on_disk():
    try:
        text = SOURCE_INDEX.read_text(encoding="utf-8")
    except OSError:
        return set()
    return set(re.findall(r'"videoId"\s*:\s*"([^"]+)"', text))


def matrix(verdicts):
    table = Counter((v.recorded, basis(v)[1]) for v in verdicts)
    levels = ["HIGH", "MEDIUM", "LOW", "WITHHELD"]
    print("today -> calculated   " + "  ".join(f"{lv:>8}" for lv in levels))
    for today in levels:
        n = sum(table[(today, c)] for c in levels)
        print(f"{today:>8} ({n:>3})       " + "  ".join(f"{table[(today, c)] or '':>8}" for c in levels))


def below(v):
    return v.recorded in TAGGED and basis(v)[1] == "LOW"


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser()
    ap.add_argument("--ledger", default=str(LEDGER))
    ap.add_argument("--refresh")
    ap.add_argument("--working-set", action="store_true")
    ap.add_argument("--targets")
    ap.add_argument("--review")
    args = ap.parse_args()

    verdicts, choices, removals = load(args.ledger)
    print(f"{len(verdicts)} latest verdicts")
    matrix(verdicts)
    first = [v for v in verdicts if below(v)]
    rise = [v for v in verdicts if v.recorded not in TAGGED and v.recorded != "WITHHELD" and basis(v)[1] in TAGGED]
    print(f"below the line: {len(first)}; above it: {len(rise)}")
    rows = Counter(basis(v)[0] for v in first)
    print("  by row: " + ", ".join(f"{r}: {n}" for r, n in sorted(rows.items())))

    if args.targets:
        with open(args.targets, "w", encoding="utf-8", newline="\n") as out:
            json.dump(
                [
                    {
                        "trackKey": v.track_key,
                        "artist": v.artist,
                        "title": v.title,
                        "pages": sorted(
                            p.url for p in v.pages.values() if p.site == "Hooktheory" and p.contributors is None
                        ),
                    }
                    for v in first
                ],
                out,
                indent=2,
                ensure_ascii=False,
            )
        print(f"wrote {len(first)} targets to {args.targets}")

    keys_first = {v.track_key for v in first}
    lifted = {}
    for origin, extra in (
        ("working set", read_working_set() if args.working_set else None),
        ("refresh", read_refresh(args.refresh) if args.refresh else None),
    ):
        if extra is None:
            continue
        reached = add_extra(verdicts, extra, origin, choices, removals)
        now = {v.track_key for v in verdicts if below(v)}
        newly = [v for v in verdicts if v.track_key in keys_first - now and v.track_key not in lifted]
        for v in newly:
            lifted[v.track_key] = origin
        print(f"+ {origin}: pages for {len(extra)} tracks, a new page on {len(reached & keys_first)} of the "
              f"{len(first)}; lifted {len(newly)}; {len(now & keys_first)} still below")
        for v in newly:
            row, conf, counted, stances = basis(v)
            print(f"    lifted: {v.artist} - {v.title} ({v.track_key}) -> {conf} by row {row}")

    still = [v for v in verdicts if v.track_key in keys_first and below(v)]
    on_disk = source_on_disk()
    unread = [v for v in still if any(r is None for r in v.readings.values())]
    print(f"still below: {len(still)}; lacking a detector reading: {len(unread)}, "
          f"of which source on disk: {sum(1 for v in unread if v.track_key in on_disk)}")
    print("final matrix:")
    matrix(verdicts)

    if args.review:
        write_review(args.review, still, unread, lifted, verdicts)
        print(f"wrote {len(still)} rows to {args.review}")


def md(text):
    return text.replace("|", "\\|")


def write_review(path, still, unread, lifted, verdicts):
    by_key = {v.track_key: v for v in verdicts}
    lines = []
    still = sorted(still, key=lambda v: (v.artist.lower(), v.title.lower()))
    for v in still:
        row, conf, counted, stances = basis(v)
        lines.append(
            f"| {md(v.artist)} – {md(v.title)} | `{v.track_key}` | {spell(v.key)}, {v.recorded.lower()} "
            f"| {row} | {md(basis_line(v, counted, stances))} | |"
        )
    lifted_lines = []
    for key, origin in lifted.items():
        v = by_key[key]
        row, conf, counted, stances = basis(v)
        lifted_lines.append(f"- {v.artist} – *{v.title}* (`{key}`): {conf} by row {row}, from the {origin}'s pages. "
                            f"{basis_line(v, counted, stances)}.")
    unread_lines = [
        f"- {v.artist} – *{v.title}* (`{v.track_key}`): unread "
        + ", ".join(n for n, r in v.readings.items() if r is None)
        for v in sorted(unread, key=lambda v: (v.artist.lower(), v.title.lower()))
    ]
    Path(path).write_text(
        TEMPLATE.format(
            count=len(still),
            lifted=len(lifted),
            lifted_lines="\n".join(lifted_lines) or "- none",
            unread=len(unread),
            unread_lines="\n".join(unread_lines) or "- none",
            rows="\n".join(lines),
        ),
        encoding="utf-8",
        newline="\n",
    )


TEMPLATE = """# Brief 31: the verdicts that drop below the tag line

Issue: #214 (a verdict shows what it rests on, and its confidence is calculated from that). Brief:
[31-verdict-basis.md](31-verdict-basis.md), Bamo's call 1: a one-off review before the switch.

Each row is a verdict tagged today (HIGH or MEDIUM) that the brief's calculation puts at LOW, after
their pages were looked up again and Hooktheory contributors fetched (`scripts/page_refresh.cs`, kept
in `%LOCALAPPDATA%\\crateside\\page-refresh.jsonl`), and the pages earlier lookups kept in the working
set were counted. Produced by `scripts/verdict_basis.py --working-set --refresh <that file> --review
<this file>`; nothing in the ledger changed, and no verdict is re-judged.

**Bamo's call**: write the key you hear, "ok" to let it park, or "keep" to keep today's key tagged.
**Row** is the calculation row that gave LOW (6: one silver page alone; 8: a page states another key;
11: keydetect and one backer with madmom dissenting at 0.80 or more, or keydetect r below 0.80; 12: madmom and Essentia against
keydetect; 13: one detector or none). Tiers: gold, silver and bronze as keydetect-harness ranks pages;
bronze pages are shown and never counted.

{count} verdicts remain, of the 113 the brief measured.

## Lifted above the line by a page ({lifted})

{lifted_lines}

## No source on disk, so a detector stayed unread ({unread})

Reading these needs the source downloaded again; not done.

{unread_lines}

## The list

| track | videoId | today | row | basis | Bamo's call |
|---|---|---|---|---|---|
{rows}
"""


if __name__ == "__main__":
    main()
