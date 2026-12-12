# /// script
# requires-python = ">=3.10"
# dependencies = []
# ///
"""Read the per-section edit history of the Hooktheory pages in the ledger (2026-12-09 note).

    uv run scripts/hooktheory_history.py history LEDGER_COPY.db HISTORY.jsonl
    uv run scripts/hooktheory_history.py versions HISTORY.jsonl VERSIONS.jsonl [--only urls.txt]
    uv run scripts/hooktheory_history.py analyze LEDGER_COPY.db HISTORY.jsonl VERSIONS.jsonl

The history and version pages need a logged-in session. It is read from the file named by the
HOOKTHEORY_COOKIE_FILE environment variable (default ~/.hooktheory-cookie): a full Cookie header value.
It is sent only to www.hooktheory.com, never to the API, and never printed, logged or saved: only parsed
fields reach the output files. A redirect to /login, a 401 or 403, a 429 or a 5xx stops the run (resume
by running it again; finished entries are skipped).

history   one request per song to /theorytab/history/<artist>/<song>/verse. Any section slug answers with
          every section's version list: number, version id, date, editor, comment, current flag.
versions  per version: /theorytab/version/id/<id> (the version's own song hash and video id), then the
          public score API for that hash (no login): keys, tempos, meters, chords, melody, video sync.
show       HISTORY.jsonl VERSIONS.jsonl URL_PART prints one page's full version table.
analyze   Markdown tables from the two files: version counts, key changes and their kind, changes after
          the ledger first cited a page, what else changed.
One request a second per host, at most.
"""

from __future__ import annotations

import hashlib
import json
import os
import re
import sqlite3
import sys
import time
import urllib.error
import urllib.request

UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36"
WWW = "https://www.hooktheory.com"
API = "https://api.hooktheory.com/v1/songs/public/{}?fields=ID,song,jsonData"
SPACING = 1.0


class Stop(Exception):
    pass


class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *a, **k):
        return None


_opener = urllib.request.build_opener(_NoRedirect)
_last: dict[str, float] = {}
requests = 0
_cookie: str | None = None


def cookie() -> str:
    global _cookie
    if _cookie is None:
        path = os.environ.get("HOOKTHEORY_COOKIE_FILE") or os.path.expanduser("~/.hooktheory-cookie")
        _cookie = open(path, encoding="utf-8").read().strip()
    return _cookie


def get(url: str, login: bool) -> tuple[int, str]:
    global requests
    host = url.split("/")[2]
    wait = _last.get(host, 0.0) + SPACING - time.monotonic()
    if wait > 0:
        time.sleep(wait)
    _last[host] = time.monotonic()
    requests += 1
    headers = {"User-Agent": UA}
    if login:
        headers["Cookie"] = cookie()
    try:
        with _opener.open(urllib.request.Request(url, headers=headers), timeout=20) as r:
            return r.status, r.read().decode("utf-8")
    except urllib.error.HTTPError as e:
        loc = e.headers.get("Location", "") if e.headers else ""
        if e.code in (301, 302, 303, 307, 308) and "/login" in loc:
            raise Stop(f"session no longer accepted (redirect to login) at {url}")
        if e.code in (401, 403, 429) or e.code >= 500:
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


def json_after(s: str, marker: str):
    i = s.find(marker)
    if i < 0:
        return None
    start = i + len(marker)
    while s[start] not in "[{":
        start += 1
    return json.JSONDecoder().raw_decode(s, start)[0]


def view_urls(db: sqlite3.Connection) -> list[str]:
    rows = db.execute("select distinct lower(Url) from Sources where Url like '%hooktheory.com/theorytab/view/%' order by 1")
    return [r[0] for r in rows]


def done_keys(path: str, key: str) -> set:
    try:
        return {json.loads(line)[key] for line in open(path, encoding="utf-8")}
    except FileNotFoundError:
        return set()


def history(db_path: str, out: str) -> int:
    urls = view_urls(sqlite3.connect(db_path))
    done = done_keys(out, "url")
    t0, n = time.monotonic(), 0
    code = 0
    try:
        with open(out, "a", encoding="utf-8", newline="\n") as f:
            for u in urls:
                if u in done:
                    continue
                m = re.search(r"/theorytab/view/([^/?#]+)/([^/?#]+)", u)
                rec: dict = {"url": u}
                status, page = get(f"{WWW}/theorytab/history/{m.group(1)}/{m.group(2)}/verse", login=True)
                rec["http"] = status
                if status == 200:
                    fl = flight(page)
                    groups = json_after(fl, '"sectionGroups":')
                    if groups is None:
                        rec["error"] = "no sectionGroups"
                    else:
                        rec["groups"] = groups
                rec["at"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
                f.write(json.dumps(rec, ensure_ascii=False) + "\n")
                f.flush()
                n += 1
    except Stop as e:
        print(f"STOPPED after {n} pages: {e}", file=sys.stderr)
        code = 1
    print(f"history: {n} new pages, {requests} requests, {time.monotonic() - t0:.0f} s")
    return code


def sig(items: list, fields: tuple) -> str:
    return hashlib.md5(json.dumps([[i.get(k) for k in fields] for i in items], sort_keys=True).encode()).hexdigest()[:10]


def summarize(score: dict) -> dict:
    chords = [c for c in score.get("chords", [])]
    notes = [n for n in score.get("notes", [])]
    yt = score.get("youtube") or {}
    return {
        "keys": [[k.get("tonic"), k.get("scale"), k.get("beat")] for k in score.get("keys", [])],
        "tempos": [[t.get("bpm"), t.get("beat")] for t in score.get("tempos", [])],
        "meters": [[m.get("numBeats"), m.get("beatUnit"), m.get("beat")] for m in score.get("meters", [])],
        "nChords": sum(1 for c in chords if not c.get("isRest")),
        "chordSig": sig(chords, ("beat", "root", "type", "inversion", "isRest", "duration", "borrowed", "applied", "adds", "omits", "suspensions", "alterations", "pedal")),
        "chords": [[c.get("beat"), c.get("root"), c.get("type"), c.get("inversion"), c.get("isRest")] for c in chords][:64],
        "nNotes": sum(1 for n in notes if not n.get("isRest")),
        "noteSig": sig(notes, ("beat", "sd", "octave", "duration", "isRest")),
        "endBeat": score.get("endBeat"),
        "video": yt.get("id"),
        "sync": [yt.get("syncStart"), yt.get("syncEnd")],
        "nSections": len(score.get("sections", [])),
    }


def versions(hist: str, out: str, only: str | None) -> int:
    allowed = {l.strip() for l in open(only, encoding="utf-8")} if only else None
    todo = []
    for line in open(hist, encoding="utf-8"):
        h = json.loads(line)
        if h.get("http") != 200 or "groups" not in h or (allowed is not None and h["url"] not in allowed):
            continue
        for g in h["groups"]:
            for v in g["versions"]:
                todo.append((h["url"], g["section"], v))
    done = done_keys(out, "id")
    t0, n = time.monotonic(), 0
    code = 0
    try:
        with open(out, "a", encoding="utf-8", newline="\n") as f:
            for url, section, v in todo:
                if v["hpId"] in done:
                    continue
                rec = {"id": v["hpId"], "url": url, "section": section, "num": v["num"]}
                status, page = get(f"{WWW}/theorytab/version/id/{v['hpId']}", login=True)
                rec["http"] = status
                if status == 200:
                    fl = flight(page)
                    m = re.search(r'"hash":"([^"]+)","youTubeID":"([^"]*)"', fl)
                    if m:
                        rec["hash"], rec["pageVideo"] = m.group(1), m.group(2)
                        s2, body = get(API.format(m.group(1)), login=False)
                        rec["apiHttp"] = s2
                        if s2 == 200:
                            d = json.loads(body)
                            rec["apiId"] = d.get("ID")
                            rec.update(summarize(json.loads(d.get("jsonData") or "{}")))
                    else:
                        rec["error"] = "no hash"
                rec["at"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
                f.write(json.dumps(rec, ensure_ascii=False) + "\n")
                f.flush()
                n += 1
    except Stop as e:
        print(f"STOPPED after {n} versions: {e}", file=sys.stderr)
        code = 1
    print(f"versions: {n} new of {len(todo)}, {requests} requests, {time.monotonic() - t0:.0f} s")
    return code


PC = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}
# Offset from a scale's tonic to the major-scale root with the same seven notes.
COLL = {"major": 0, "minor": 3, "dorian": 10, "phrygian": 8, "lydian": 7, "mixolydian": 5, "locrian": 1}
NAMES = ["C", "Db", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"]


def pc_of(tonic: str) -> int:
    return (PC[tonic[0]] + sum(1 if c == "#" else -1 for c in tonic[1:])) % 12


def kname(k: tuple) -> str:
    return f"{NAMES[k[0]]} {k[1]}"


def keyset(v: dict) -> tuple:
    """The key list of a version as ((pitch class, scale), ...) in order, repeats collapsed."""
    out = []
    for t, sc, _ in v.get("keys") or []:
        k = (pc_of(t), sc)
        if not out or out[-1] != k:
            out.append(k)
    return tuple(out)


def coll_of(k: tuple) -> int | None:
    return (k[0] + COLL[k[1]]) % 12 if k[1] in COLL else None


def kind_of_change(a: tuple, b: tuple) -> str:
    """How the opening key moved between two versions."""
    if not a or not b:
        return "no key on one side"
    ca, cb = coll_of(a[0]), coll_of(b[0])
    if ca is None or cb is None:
        return "non-diatonic scale"
    if ca == cb:
        return "same collection"
    # Steps apart on the circle of fifths: 1 step means the two scales differ by one note.
    k = ((cb - ca) * 7) % 12
    d = min(k, 12 - k)
    return f"other collection, {d} step{'s' if d > 1 else ''}" if d < 3 else "other collection, 3+ steps"


def utc(text: str) -> float:
    from datetime import datetime, timezone

    d = datetime.fromisoformat(text.replace(" ", "T"))
    if d.tzinfo is None:
        d = d.replace(tzinfo=timezone.utc)
    return d.timestamp()


def load(hist: str, vers: str):
    pages = {}
    for line in open(hist, encoding="utf-8"):
        h = json.loads(line)
        if "groups" in h:
            pages[h["url"]] = h
    vd = {}
    for line in open(vers, encoding="utf-8"):
        r = json.loads(line)
        if r.get("apiHttp") == 200:
            vd[r["id"]] = r
    return pages, vd


def link(u: str) -> str:
    return "/".join(u.split("/")[-2:])


def analyze(db_path: str, hist: str, vers: str) -> int:
    from collections import Counter, defaultdict

    pages, vd = load(hist, vers)
    series = {}
    missing = 0
    for u, h in pages.items():
        for g in h["groups"]:
            seq = []
            for v in sorted(g["versions"], key=lambda x: x["num"]):
                s = vd.get(v["hpId"])
                if s is None:
                    missing += 1
                    continue
                seq.append({**v, **s, "t": utc(v["date"])})
            series[(u, g["section"])] = seq
    nver = sum(len(s) for s in series.values())
    print(f"## Coverage\n\n{len(pages)} pages with history, {len(series)} sections, {nver} versions read "
          f"({missing} listed but not read, on {sum(1 for h in pages.values() if any(v['hpId'] not in vd for g in h['groups'] for v in g['versions']))} pages)\n")

    nv = Counter(min(len(s), 10) for s in series.values())
    print("| versions in a section | sections |\n|---|---|")
    for k in sorted(nv):
        print(f"| {'10+' if k == 10 else k} | {nv[k]} |")
    editors = Counter(v["editor"] for s in series.values() for v in s)
    print(f"\nDistinct editors {len(editors)}; top 5 hold {sum(c for _, c in editors.most_common(5))} of {nver} versions; "
          f"versions with a comment {sum(1 for s in series.values() for v in s if v['comment'] not in ('', 'null'))}\n")
    pe = defaultdict(set)
    for (u, _), s in series.items():
        pe[u] |= {v["editor"] for v in s}
    per_page_editors = Counter(min(len(x), 6) for x in pe.values())
    print("| editors on a page | pages |\n|---|---|")
    for k in sorted(per_page_editors):
        print(f"| {k}{'+' if k == 6 else ''} | {per_page_editors[k]} |")

    events = []
    blank = sum(1 for s in series.values() for v in s if not keyset(v))
    print(f"\nVersions whose score carries no key (blanked): {blank}; the key comparisons skip them.")
    reverts = 0
    net = Counter()
    for (u, sec), s in series.items():
        s = [v for v in s if keyset(v)]
        if len(s) > 1:
            net[kind_of_change(keyset(s[0]), keyset(s[-1])) if keyset(s[0])[:1] != keyset(s[-1])[:1] else "same opening key"] += 1
        for i, (a, b) in enumerate(zip(s, s[1:])):
            if keyset(a) != keyset(b) and any(keyset(b) == keyset(x) for x in s[:i]):
                reverts += 1
        for a, b in zip(s, s[1:]):
            ka, kb = keyset(a), keyset(b)
            if ka != kb:
                kind = kind_of_change(ka, kb) if ka[:1] != kb[:1] else "opening key kept, key list changed"
                events.append((u, sec, a, b, kind, ka, kb))
    kinds = Counter(e[4] for e in events)
    secs = {(e[0], e[1]) for e in events}
    pgs = {e[0] for e in events}
    print(f"\n## Key changes\n\nSections that ever changed key {len(secs)} of {len(series)}; pages {len(pgs)} of {len(pages)}; "
          f"events {len(events)}\n")
    print("| kind | events |\n|---|---|")
    for k, c in kinds.most_common():
        print(f"| {k} | {c} |")
    print(f"\nChanges that return a section to a key it already had in an earlier version: {reverts} of {len(events)}.\n")
    print("| first keyed version against the current one | sections |\n|---|---|")
    for k, c in net.most_common():
        print(f"| {k} | {c} |")
    per = Counter(sum(1 for e in events if (e[0], e[1]) == x) for x in secs)
    print("\n| key changes in one section | sections |\n|---|---|")
    for k in sorted(per):
        print(f"| {k} | {per[k]} |")

    def name(ks):
        return "/".join(kname(k) for k in ks) or "none"

    def row(e):
        u, sec, a, b, kind, ka, kb = e
        c = b["comment"] if b["comment"] != "null" else ""
        return f"| {link(u)} | {sec} | v{a['num']}>v{b['num']} | {b['date'][:10]} | {b['editor']} | {name(ka)} > {name(kb)} | {c[:60]} |"

    hdr = "| page | section | versions | date | editor | change | comment |\n|---|---|---|---|---|---|---|"
    print("\n### Key changes to another collection, or non-diatonic, individually\n")
    print(hdr)
    for e in sorted(events, key=lambda e: (e[0], e[1], e[2]["num"])):
        if e[4] not in ("same collection", "opening key kept, key list changed"):
            print(row(e))

    print("\n### Same-collection flips: does the section stay in its collection?\n")
    flips = defaultdict(list)
    for e in events:
        flips[(e[0], e[1])].append(e)
    stay = 0
    leave = []
    for key, ev in flips.items():
        if not any(e[4] == "same collection" for e in ev):
            continue
        cs = {coll_of(keyset(v)[0]) for v in series[key] if keyset(v)}
        if len(cs) == 1:
            stay += 1
        else:
            leave.append(key)
    print(f"Sections with at least one same-collection flip: {stay + len(leave)}. Collection constant over every version: {stay}. "
          f"Collection changed at some point: {len(leave)}.\n")
    for u, sec in leave:
        print(f"- {link(u)} {sec}: " + " ".join(f"v{v['num']} {name(keyset(v))}" for v in series[(u, sec)]))
    print("\n### Same-collection flips, individually\n")
    print(hdr)
    for e in sorted(events, key=lambda e: (e[0], e[1], e[2]["num"])):
        if e[4] == "same collection":
            print(row(e))

    print("\n## What contributors change between consecutive versions\n")
    ch = Counter()
    combos = Counter()
    bpm_kind = Counter()
    pairs = 0
    for s in series.values():
        for a, b in zip(s, s[1:]):
            pairs += 1
            f = []
            if keyset(a) and keyset(b) and keyset(a) != keyset(b):
                f.append("key")
            if a["tempos"] != b["tempos"]:
                f.append("BPM")
                x, y = (a["tempos"] or [[0]])[0][0], (b["tempos"] or [[0]])[0][0]
                r = max(x, y) / min(x, y) if x and y else 0
                bpm_kind["same first tempo, list changed" if x == y else "half or double time" if abs(r - 2) < 0.08
                         else "within 5%" if r < 1.05 else "5% to 25%" if r < 1.25 else "25% or more"] += 1
            if a["meters"] != b["meters"]:
                f.append("meter")
            if a["chordSig"] != b["chordSig"]:
                f.append("chords")
            if a["noteSig"] != b["noteSig"]:
                f.append("melody")
            if a["video"] != b["video"]:
                f.append("video")
            elif any(abs((x or 0) - (y or 0)) > 0.0005 for x, y in zip(a["sync"], b["sync"])):
                f.append("sync")
            for x in f:
                ch[x] += 1
            combos[tuple(f) or ("nothing visible",)] += 1
    print(f"{pairs} consecutive version pairs.\n\n| changed | pairs |\n|---|---|")
    for k in ("key", "BPM", "meter", "chords", "melody", "video", "sync"):
        print(f"| {k} | {ch[k]} |")
    print("\n| combination | pairs |\n|---|---|")
    for k, c in combos.most_common(12):
        print(f"| {' + '.join(k)} | {c} |")
    print("\n| BPM change | pairs |\n|---|---|")
    for k, c in bpm_kind.most_common():
        print(f"| {k} | {c} |")
    pg_first = {}
    for (u, sec), s in series.items():
        if s:
            pg_first[u] = min(pg_first.get(u, 9e18), s[0]["t"])
    late_rows = [k for k, s in series.items() if s and s[0]["t"] - pg_first[k[0]] > 86400]
    print(f"\nSections created more than a day after the page's first version: {len(late_rows)} of {len(series)}.")

    db = sqlite3.connect(db_path)
    rows = db.execute(
        "select lower(s.Url), r.Id, r.Song, r.RecordedAt from Sources s join Runs r on r.Id = s.RunId "
        "where s.Url like '%hooktheory.com/theorytab/view/%' order by r.RecordedAt"
    ).fetchall()
    first = {}
    for u, rid, song, at in rows:
        first.setdefault(u, utc(at))
    print("\n## After the ledger first cited a page\n")
    post_ver = 0
    post_pages = set()
    post_key = []
    for (u, sec), s in series.items():
        if u not in first:
            continue
        for i, v in enumerate(s):
            if v["t"] > first[u] and i > 0:
                post_ver += 1
                post_pages.add(u)
        for a, b in zip([v for v in s if keyset(v)], [v for v in s if keyset(v)][1:]):
            if b["t"] > first[u] and keyset(a) != keyset(b):
                post_key.append((u, sec, a, b))
    cited = [u for u in pages if u in first]
    print(f"Pages cited by the ledger {len(cited)}; pages with a version after first citation {len(post_pages)} "
          f"({100 * len(post_pages) / max(1, len(cited)):.0f}%); versions after first citation {post_ver}; "
          f"key changes after first citation {len(post_key)} on {len({k[0] for k in post_key})} pages.\n")
    kc = Counter(kind_of_change(keyset(a), keyset(b)) if keyset(a)[:1] != keyset(b)[:1] else "key list only" for _, _, a, b in post_key)
    print("| kind of key change after first citation | events |\n|---|---|")
    for k, c in kc.most_common():
        print(f"| {k} | {c} |")
    gaps = sorted((min(v["t"] for v in series[k] if v["t"] > first[k[0]]) - first[k[0]]) / 86400
                  for k in series if k[0] in first and any(v["t"] > first[k[0]] for v in series[k]))
    if gaps:
        print(f"\nDays from first citation to the first later version: median {gaps[len(gaps) // 2]:.0f}, max {gaps[-1]:.0f}.")

    latest = {}
    for rid, song, at, tonic, mode, conf, by in db.execute(
        "select Id, Song, RecordedAt, Tonic, Mode, Confidence, DecidedBy from Runs order by RecordedAt"
    ):
        latest[song.lower()] = (rid, at, tonic, mode, conf, by)
    cite = defaultdict(set)
    for rid, url in db.execute("select RunId, lower(Url) from Sources where Url like '%hooktheory.com/theorytab/view/%'"):
        cite[rid].add(url)

    def reading(u, t):
        out = []
        for (uu, sec), s in series.items():
            if uu == u:
                vs = [v for v in s if v["t"] <= t and keyset(v)]
                if vs:
                    out.append((sec, keyset(vs[-1])))
        return out

    print("\n### Latest verdicts whose cited page changed key after the run\n")
    print("| song | verdict | confidence | decided by | run | reading at the run | reading now | kind |\n|---|---|---|---|---|---|---|---|")
    n = 0
    for song, (rid, at, tonic, mode, conf, by) in sorted(latest.items()):
        for u in sorted(cite.get(rid, ())):
            if u not in pages:
                continue
            then, now = reading(u, utc(at)), reading(u, 9e18)
            d = dict(then)
            moved = [(sec, d[sec], k) for sec, k in now if sec in d and d[sec][:1] != k[:1]]
            if not moved:
                continue
            n += 1
            f = lambda r: "; ".join(f"{sec}: {name(k)}" for sec, k in r)
            kinds_ = sorted({kind_of_change(a, b) for _, a, b in moved})
            print(f"| {song} | {tonic} {mode} | {conf} | {by} | {at[:10]} | {f(then)} | {f(now)} | {', '.join(kinds_)} |")
    print(f"\n{n} verdict/page pairs.")
    return 0


if __name__ == "__main__":
    a = sys.argv[1:]
    sys.stdout.reconfigure(encoding="utf-8")
    if len(a) == 4 and a[0] == "show":
        pages, vd = load(a[1], a[2])
        for u, h in pages.items():
            if a[3] in u:
                print(f"### {link(u)}\n\n| section | v | date | editor | key | BPM | chords | notes | video | comment |\n|---|---|---|---|---|---|---|---|---|---|")
                for g in h["groups"]:
                    for v in sorted(g["versions"], key=lambda x: x["num"]):
                        s = vd.get(v["hpId"], {})
                        ks = " / ".join(kname(k) for k in keyset(s)) if s.get("keys") else "-"
                        bpm = "/".join(str(t[0]) for t in s.get("tempos", [])) or "-"
                        c = "" if v["comment"] == "null" else v["comment"][:70]
                        print(f"| {g['section']} | {v['num']} | {v['date'][:10]} | {v['editor']} | {ks} | {bpm} | {s.get('nChords', '-')} | "
                              f"{s.get('nNotes', '-')} | {s.get('video') or '-'} | {c} |")
        sys.exit(0)
    if len(a) == 4 and a[0] == "analyze":
        sys.exit(analyze(a[1], a[2], a[3]))
    if len(a) == 3 and a[0] == "history":
        sys.exit(history(a[1], a[2]))
    if a[:1] == ["versions"] and len(a) in (3, 5):
        sys.exit(versions(a[1], a[2], a[4] if len(a) == 5 else None))
    print(__doc__)
    sys.exit(2)
