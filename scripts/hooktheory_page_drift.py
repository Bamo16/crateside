# /// script
# requires-python = ">=3.10"
# dependencies = []
# ///
"""Measure how Hooktheory pages differ now from when crateside read them (2026-12-09 note).

    uv run scripts/hooktheory_page_drift.py fetch LEDGER_COPY.db OUT.jsonl
    uv run scripts/hooktheory_page_drift.py analyze LEDGER_COPY.db OUT.jsonl [PAGE_REFRESH.jsonl]

`fetch` reads the ledger (a COPY of ledger.db, never the live file), takes every distinct
hooktheory.com/theorytab/view URL in Sources, and reads each page the way crateside does (the page's
flight payload, then each section's score from api.hooktheory.com, no login): one request a second
in all, stops at the first 403, 429 or 5xx, and resumes where OUT.jsonl ends. Each line also keeps
`contributors.lastEditor` (name and date of the page's latest edit), which is the only time the
anonymous page gives. The per-section history and version pages need a login and are not read.
`analyze` compares those lines with what the ledger and earlier page snapshots recorded.
"""

from __future__ import annotations

import json
import re
import sqlite3
import sys
import time
import urllib.error
import urllib.request

UA = "crateside/1.0 ( https://github.com/Bamo16/crateside )"
API = "https://api.hooktheory.com/v1/songs/public/{}?fields=ID,xmlData,song,jsonData"
ANCHOR = '"sections":[{"wikiHash"'
SPACING = 1.0


class Stop(Exception):
    pass


_last = 0.0
requests = 0


def get(url: str) -> tuple[int, str]:
    """One GET, at least SPACING seconds after the last. 403, 429 and 5xx stop the run."""
    global _last, requests
    wait = _last + SPACING - time.monotonic()
    if wait > 0:
        time.sleep(wait)
    _last = time.monotonic()
    requests += 1
    req = urllib.request.Request(url, headers={"User-Agent": UA})
    try:
        with urllib.request.urlopen(req, timeout=15) as r:
            return r.status, r.read().decode("utf-8")
    except urllib.error.HTTPError as e:
        if e.code in (403, 429) or e.code >= 500:
            raise Stop(f"HTTP {e.code} at {url}")
        return e.code, ""
    except (urllib.error.URLError, TimeoutError) as e:
        raise Stop(f"{type(e).__name__} at {url}")


def flight(page: str) -> str:
    chunks = []
    for m in re.finditer(r"self\.__next_f\.push\((\[.*?\])\)</script>", page, re.S):
        try:
            arr = json.loads(m.group(1))
        except json.JSONDecodeError:
            continue
        if len(arr) > 1 and isinstance(arr[1], str):
            chunks.append(arr[1])
    return "".join(chunks)


def object_around(s: str, anchor: str) -> dict | None:
    i = s.find(anchor)
    if i < 0:
        return None
    depth, start = 0, i
    while start > 0:
        start -= 1
        if s[start] == "}":
            depth += 1
        elif s[start] == "{":
            if depth == 0:
                break
            depth -= 1
    depth, in_str, escaped = 0, False, False
    for end in range(start, len(s)):
        c = s[end]
        if in_str:
            if escaped:
                escaped = False
            elif c == "\\":
                escaped = True
            elif c == '"':
                in_str = False
        elif c == '"':
            in_str = True
        elif c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return json.loads(s[start : end + 1])
    return None


def read_page(url: str) -> dict:
    code, page = get(url)
    if code != 200:
        return {"url": url, "http": code}
    song = object_around(flight(page), ANCHOR)
    if song is None:
        return {"url": url, "http": code, "error": "no song object"}
    con = song.get("contributors") or {}
    sections = []
    for s in song["sections"]:
        sec = {k: s.get(k) for k in ("name", "hash", "key", "scale", "tempo", "meter", "rel", "pctChord", "pctMelody")}
        code2, body = get(API.format(s["hash"]))
        if code2 == 200:
            score = json.loads(json.loads(body).get("jsonData") or "{}")
            top = score.get("score") or {}
            parts = top.get("sections") or []
            yt = top.get("youtube") or {}
            # Hookpad 3 scores keep the section under score.sections; older ones at the top level.
            keys = [k for p in parts for k in p.get("keys", [])] or score.get("keys", [])
            chords = [c for p in parts for c in p.get("chords", [])] or score.get("chords", [])
            notes = [n for p in parts for n in p.get("notes", [])] or score.get("notes", [])
            sec["scoreKeys"] = [[k.get("tonic"), k.get("scale"), k.get("startTick", k.get("beat"))] for k in keys]
            sec["chords"] = sum(1 for c in chords if not c.get("isRest"))
            sec["notes"] = len(notes)
            sec["video"] = yt.get("id")
            sec["span"] = [yt.get("syncStart"), yt.get("syncEnd")]
        else:
            sec["scoreHttp"] = code2
        sections.append(sec)
    return {
        "url": url,
        "http": code,
        "contributors": con.get("names", []),
        "lastEditor": con.get("lastEditor"),
        "video": song.get("youTubeID"),
        "sections": sections,
    }


def view_urls(db: sqlite3.Connection) -> list[str]:
    rows = db.execute(
        "select distinct lower(Url) from Sources where Url like '%hooktheory.com/theorytab/view/%' order by 1"
    )
    return [r[0] for r in rows]


def fetch(db_path: str, out: str) -> int:
    urls = view_urls(sqlite3.connect(db_path))
    try:
        done = {json.loads(line)["url"] for line in open(out, encoding="utf-8")}
    except FileNotFoundError:
        done = set()
    t0 = time.monotonic()
    n = 0
    try:
        with open(out, "a", encoding="utf-8", newline="\n") as f:
            for u in urls:
                if u in done:
                    continue
                rec = read_page(u)
                rec["at"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
                f.write(json.dumps(rec, ensure_ascii=False) + "\n")
                f.flush()
                n += 1
    except Stop as e:
        print(f"STOPPED after {n} pages ({len(done) + n} of {len(urls)}): {e}", file=sys.stderr)
        return 1
    finally:
        print(f"fetched {n} new pages, {requests} requests, {time.monotonic() - t0:.0f} s")
    return 0


PC = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}
# Offset from a mode's tonic to the root of the major scale sharing its notes.
COLLECTION = {"ionian": 0, "aeolian": 3, "major": 0, "minor": 3, "dorian": 10, "phrygian": 8, "lydian": 7, "mixolydian": 5, "locrian": 1}


def key_of(text: str | None) -> tuple[int, str] | None:
    """(pitch class, mode) of "Db major" / "C♯ minor"; None when it is not a key."""
    m = re.match(r"^\s*([A-G])\s*([#b♯♭]*)\s+(\w+)\s*$", text or "")
    if not m or m.group(3).lower() not in COLLECTION:
        return None
    pc = PC[m.group(1)] + sum(1 if c in "#♯" else -1 for c in m.group(2))
    mode = {"ionian": "major", "aeolian": "minor"}.get(m.group(3).lower(), m.group(3).lower())
    return pc % 12, mode


def collection(k: tuple[int, str]) -> int:
    return (k[0] + COLLECTION[k[1]]) % 12


def page_keys(rec: dict) -> set[tuple[int, str]]:
    """Every key the page states now: each section's own key and each key change inside its score."""
    out = set()
    for s in rec.get("sections", []):
        if k := key_of(f"{s.get('key')} {s.get('scale')}"):
            out.add(k)
        for tonic, scale, _ in s.get("scoreKeys", []):
            if k := key_of(f"{tonic} {scale}"):
                out.add(k)
    return out


def relation(a: tuple[int, str], b: set[tuple[int, str]], rec: dict | None = None) -> str:
    if rec and any(s.get("scale") not in COLLECTION and s.get("scale") for s in rec.get("sections", [])):
        return "not comparable (non-diatonic scale on the page)"
    if a in b:
        return "same"
    if any(collection(x) == collection(a) for x in b):
        return "same collection"
    return "other"


def when(text: str) -> float:
    from datetime import datetime

    return datetime.fromisoformat(text).timestamp()


def analyze(db_path: str, drift: str, refresh: str | None) -> int:
    from collections import Counter, defaultdict

    db = sqlite3.connect(db_path)
    now = {}
    for line in open(drift, encoding="utf-8"):
        r = json.loads(line)
        now[r["url"]] = r
    ok = {u: r for u, r in now.items() if r.get("http") == 200 and "sections" in r}
    print(f"pages read {len(now)}, answered with a tab {len(ok)}, other status "
          f"{dict(Counter(r.get('http') for r in now.values() if r['url'] not in ok))}")

    latest = {}
    for song, rid, at, tonic, mode, conf, by in db.execute(
        "select Song,Id,RecordedAt,Tonic,Mode,Confidence,DecidedBy from Runs order by RecordedAt"
    ):
        latest[song.lower()] = (rid, at, tonic, mode, conf, by)
    songs_of = {}
    rows = db.execute(
        "select lower(s.Url),r.Id,r.Song,r.RecordedAt,"
        "case when s.StatesMode is null then s.StatesKey else substr(s.StatesKey,1,instr(s.StatesKey,' '))||s.StatesMode end,"
        "s.Kind from Sources s join Runs r on r.Id=s.RunId "
        "where s.Url like '%hooktheory.com/theorytab/view/%' order by r.RecordedAt"
    ).fetchall()

    # 1. Edited after the ledger read it (lastEditor.date is the page's latest edit).
    first_read = {}
    for url, rid, song, at, states_key, kind in rows:
        first_read.setdefault(url, at)
        songs_of.setdefault(url, set()).add(song.lower())
    edited = {u: ok[u]["lastEditor"]["date"] / 1000 for u in ok if (ok[u].get("lastEditor") or {}).get("date")}
    after_first = {u for u in edited if edited[u] > when(first_read[u])}
    print(f"\npages with a last-edit date {len(edited)} of {len(ok)}")
    print(f"pages edited after the ledger first cited them: {len(after_first)}")
    gaps = sorted((edited[u] - when(first_read[u])) / 86400 for u in after_first)
    if gaps:
        print(f"  days between first citation and last edit: min {gaps[0]:.1f}, median {gaps[len(gaps)//2]:.1f}, max {gaps[-1]:.1f}")
    row_after = [(u, rid, song, at, sk, kind) for u, rid, song, at, sk, kind in rows if u in edited and edited[u] > when(at)]
    print(f"source rows whose page was last edited after that run: {len(row_after)} of {sum(1 for r in rows if r[0] in edited)}")

    # 2. The key a source stated then vs the keys the page states now.
    print("\nstated key at run time vs the keys the page states now (source rows)")
    tab = defaultdict(Counter)
    detail = []
    for url, rid, song, at, sk, kind in rows:
        if url not in ok or not (k := key_of(sk)):
            continue
        rel = relation(k, page_keys(ok[url]), ok[url])
        after = edited.get(url, 0) > when(at)
        tab["edited after run" if after else "not edited since"][rel] += 1
        if rel != "same":
            detail.append((rel, after, song, sk, url, at, rid))
    for g, c in tab.items():
        print(f"  {g}: " + ", ".join(f"{k} {v}" for k, v in sorted(c.items())) + f" (total {sum(c.values())})")
    print("  rows with a stated key that does not parse:", sum(1 for r in rows if r[0] in ok and not key_of(r[4])))
    print("\nrows where the page no longer states the key (relation, edited after, song, stated, url):")
    for d in sorted(detail):
        print("  ", d[0], "|", "edited-after" if d[1] else "not-edited", "|", d[2], "|", d[3], "|", d[4].split("view/")[1])

    # 3. Does a current verdict rest on a reading that has since changed?
    print("\nlatest verdicts whose Hooktheory source reading no longer matches the page, page edited after the run:")
    nverd = 0
    seen = set()
    for url, rid, song, at, sk, kind in rows:
        if latest.get(song.lower(), (None,))[0] != rid or url not in ok or (rid, url) in seen:
            continue
        seen.add((rid, url))
        nverd += 1
        _, _, tonic, mode, conf, by = latest[song.lower()]
        k = key_of(sk)
        if k and relation(k, page_keys(ok[url]), ok[url]) != "same":
            vk = key_of(f"{tonic} {mode}") if tonic else None
            print("  ", song, "|", kind, "| stated", sk, "| verdict", tonic, mode, conf, by,
                  "| verdict vs page now:", relation(vk, page_keys(ok[url])) if vk else "-",
                  "| edited-after" if edited.get(url, 0) > when(at) else "| not edited since")
    print(f"  (checked {nverd} latest-run Hooktheory source rows)")

    # 4. Disagreement inside the page now: sections stating different keys, and key changes inside a score.
    inner = Counter()
    for u, r in ok.items():
        secs = {k for s in r["sections"] if (k := key_of(f"{s.get('key')} {s.get('scale')}"))}
        ch = any(len({(t, sc) for t, sc, _ in s.get("scoreKeys", [])}) > 1 for s in r["sections"])
        cols = {collection(k) for k in secs | page_keys(r)}
        inner["pages"] += 1
        inner["sections state >1 key"] += len(secs) > 1
        inner["  ...all in one collection"] += len(secs) > 1 and len({collection(k) for k in secs}) == 1
        inner["  ...more than one collection"] += len({collection(k) for k in secs}) > 1
        inner["a score changes key inside a section"] += ch
        inner["page states >1 collection (incl. in-score)"] += len(cols) > 1
    print("\nthe pages as they stand now:", dict(inner))

    # 5. Earlier page snapshots (ledger Lookups, page-refresh.jsonl) against now.
    snaps = defaultdict(list)  # url -> [(time, {section: dict})]
    def add(url, at, page):
        tabd = page.get("tab") or {}
        keys = {(k.get("section") or "").lower(): k for k in (page.get("keys") or []) if isinstance(k, dict)}
        secs = {}
        for s in tabd.get("sections", []):
            kk = keys.get(s["name"].lower(), {})
            secs[s["name"].lower()] = {
                "key": kk.get("key"), "tempo": kk.get("tempo"), "chords": s.get("chords"),
                "pctChord": s.get("percentChord"), "pctMelody": s.get("percentMelody"),
                "span": (s.get("syncStart"), s.get("syncEnd")), "video": s.get("videoId"),
            }
        if secs:
            snaps[url.lower()].append((at, secs))
    for at, lk in db.execute("select RecordedAt,Lookups from Runs where Lookups is not null"):
        for l in json.loads(lk):
            for p in l.get("pages", []):
                if l["site"] == "Hooktheory" and "/theorytab/view/" in p["url"]:
                    add(p["url"], at, p)
    if refresh:
        for line in open(refresh, encoding="utf-8"):
            d = json.loads(line)
            for l in d["lookups"]:
                for p in l.get("pages", []):
                    if l["site"] == "Hooktheory" and "/theorytab/view/" in p["url"]:
                        add(p["url"], d["at"], p)
    fields = Counter()
    secs_cmp = pages_cmp = pages_changed = 0
    changed_rows = []
    for url, lst in snaps.items():
        if url not in ok:
            continue
        lst.sort(key=lambda x: x[0])
        at, old = lst[0]
        cur = {}
        for s in ok[url]["sections"]:
            cur[s["name"].lower()] = s
        page_diff = set()
        compared = 0
        for name, o in old.items():
            c = cur.get(name)
            if not c:
                fields["section gone"] += 1
                page_diff.add("section gone")
                continue
            compared += 1
            diffs = []
            ok_old, ok_new = key_of(o["key"]), key_of(f"{c.get('key')} {c.get('scale')}")
            if ok_old != ok_new:
                diffs.append("key (same collection)" if ok_old and ok_new and collection(ok_old) == collection(ok_new) else "key (other)")
            if o["tempo"] is not None and o["tempo"] != c.get("tempo"):
                diffs.append("BPM")
            if o["chords"] is not None and c.get("chords") is not None and o["chords"] != c["chords"]:
                diffs.append("chord count")
            if o["pctChord"] is not None and c.get("pctChord") is not None and abs(o["pctChord"] - c["pctChord"]) > 0.5:
                diffs.append("chord coverage %")
            if o["pctMelody"] is not None and c.get("pctMelody") is not None and abs(o["pctMelody"] - c["pctMelody"]) > 0.5:
                diffs.append("melody coverage %")
            cs = c.get("span") or [None, None]
            if o["span"][0] is not None and cs[0] is not None and (abs(o["span"][0] - cs[0]) > 1e-6 or abs(o["span"][1] - cs[1]) > 1e-6):
                diffs.append("video sync")
            if diffs:
                changed_rows.append((url.split("view/")[1], name, at[:10], diffs))
            for d in diffs:
                fields[d] += 1
                page_diff.add(d)
        for name in cur:
            if name not in old:
                fields["section added"] += 1
                page_diff.add("section added")
        secs_cmp += compared
        pages_cmp += 1
        pages_changed += bool(page_diff)
    print(f"\nearlier snapshot vs now: {pages_cmp} pages, {secs_cmp} sections compared; pages with any change: {pages_changed}")
    for k, v in fields.most_common():
        print(f"  {k}: {v} sections")
    for r in changed_rows:
        print("   ", r)
    return 0


if __name__ == "__main__":
    if len(sys.argv) >= 4 and sys.argv[1] == "fetch":
        sys.exit(fetch(sys.argv[2], sys.argv[3]))
    if len(sys.argv) >= 4 and sys.argv[1] == "analyze":
        for stream in (sys.stdout, sys.stderr):
            stream.reconfigure(encoding="utf-8")
        sys.exit(analyze(sys.argv[2], sys.argv[3], sys.argv[4] if len(sys.argv) > 4 else None))
    print(__doc__)
    sys.exit(2)
