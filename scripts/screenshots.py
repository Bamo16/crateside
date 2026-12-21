"""Retakes the README's screenshots from the made-up demo library (ADR 0074).

    uv run --no-project --with playwright python scripts/screenshots.py

Builds crateside and the demo generator from a scratch copy of the repo (a build into the repo's own
obj folder would break a crateside someone is running from it), writes a demo library into a scratch folder, starts
crateside on port 5099 against it with no workers, shoots docs/images/*.png in headless Edge,
and stops what it started. It never touches the app on port 5027 or the real %APPDATA%\crateside.
"""

import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import unicodedata
import urllib.error
import urllib.request
from pathlib import Path
from urllib.parse import quote

from playwright.sync_api import Page, sync_playwright

ROOT = Path(__file__).resolve().parent.parent
IMAGES = ROOT / "docs" / "images"
PORT = 5099
URL = f"http://localhost:{PORT}"
VIEWPORT = {"width": 1600, "height": 900}
# A window as wide as the maintainer's, for the Tools shot.
WIDE = {"width": 1900, "height": 1000}
FIRST_TRACK = "DemoTrack05"
# The maintainer's running app, only ever read from, and the song of his the page shots show: it has a kept source and a drums guide.
MAINTAINER_APP = "http://localhost:5027"
REAL_SONG = (FIRST_TRACK, "Jb6gcoR266U")
# The Tracks page lists every song; its screenshot stops after this many rows.
TRACK_ROWS = 17
TOOLS_SONG = "adele - rolling in the deep"


def run(*args: str, cwd: Path = ROOT, env: dict | None = None) -> None:
    subprocess.run(args, cwd=cwd, check=True, env=env)


def kept_name(key: str) -> str:
    """crateside's file name for a track key (CoverArt.FileNameOf)."""
    return "".join(
        c if c in "abcdefghijklmnopqrstuvwxyz0123456789-_" else "^" + c.lower() if c.isupper() and c.isascii() else f"~{ord(c):04x}"
        for c in key
    )


def squash(text: str) -> str:
    return "".join(c for c in unicodedata.normalize("NFKD", text).lower() if c.isalnum() and c.isascii())


def app_get(path: str) -> tuple[str, bytes] | None:
    """A read-only GET of the maintainer's running app (the one place his data is read through crateside itself)."""
    try:
        with urllib.request.urlopen(f"{MAINTAINER_APP}{path}", timeout=60) as response:
            return response.headers.get("Content-Type", ""), response.read()
    except OSError:
        return None


def cover_of(keys: list[str], art: Path) -> bytes | None:
    """The cover the maintainer's app shows for a song: what its track page's image asks for (/art/<key>?size=full), the first
    of the song's keys that has a picture (the app answers a grey placeholder SVG for none). With the app down, the pictures it
    keeps (art/<key>.full) are the same files."""
    for key in keys:
        if (got := app_get(f"/art/{quote(key)}?size=full")) is not None:
            if got[0].startswith("image/") and "svg" not in got[0]:
                return got[1]
        elif (kept := art / f"{kept_name(key)}.full").exists():
            return kept.read_bytes()

    return None


def real_song(demo_id: str, key: str, to: Path) -> bool:
    """Copies the maintainer's own files of one song (its vocal, instrumental, kept source and drums warp guide, each with the
    Live sidecar beside it) into scratch, read-only, for the demo to play and to draw the warp view's lanes from."""
    got = app_get(f"/api/tracks/{quote(key)}")

    if got is None:
        return False

    track = json.loads(got[1])
    files = {stem["label"]: Path(stem["path"]) for stem in track["stems"]}
    files["Drums"] = Path(track["row"]["warpGuidePath"] or "")
    wanted = {"Vocal - Full": "vocal", "Instrumental - Full": "instrumental", "Source": "source", "Drums": "drums"}

    if any(label not in files or not files[label].exists() or not Path(f"{files[label]}.asd").exists() for label in wanted):
        return False

    to.mkdir(parents=True)

    for label, role in wanted.items():
        shutil.copyfile(files[label], to / f"{role}.flac")
        shutil.copyfile(f"{files[label]}.asd", to / f"{role}.flac.asd")

    return True


def real_assets(demo: Path, covers: Path, real: Path) -> dict:
    """Copies the maintainer's own cover of each demo song, and the real files of the song the page shots show, into scratch.

    Reads crateside's kept data (%LOCALAPPDATA%\\crateside, %APPDATA%\\crateside) and his running app, and never writes to either.
    Without it (anyone else's machine) the demo falls back to made-up covers and silence. A song with no cover in his app is
    returned in `skip`: the demo leaves it out rather than show a grey box.
    """
    data = Path(os.environ.get("LOCALAPPDATA", "")) / "crateside"
    index_file = data / "source-index.json"

    if not index_file.exists():
        return {"covers": "made-up", "skip": []}

    # Every key crateside knows a song by, under the song's squashed "artist - title".
    by_song: list[tuple[str, str]] = [(squash(entry["song"]), entry["videoId"]) for entry in json.loads(index_file.read_text(encoding="utf-8"))]
    names = Path(os.environ.get("APPDATA", "")) / "crateside" / "names.json"

    if names.exists():
        by_song += [(squash(name["displayTitle"]), key) for key, name in json.loads(names.read_text(encoding="utf-8")).items()]

    covers.mkdir()

    # The songs still in flight are written in DemoCast.cs: new("DemoTrack04", "Michael Jackson", "Beat It", ...).
    in_flight = [
        {"videoId": video, "artist": artist, "title": title}
        for video, artist, title in re.findall(
            r'"(DemoTrack\d+)",\s*"([^"]+)",\s*"([^"]+)"', (demo / "DemoCast.cs").read_text(encoding="utf-8")
        )
    ]
    skip: list[str] = []
    real_id, real_key = REAL_SONG

    for track in [*json.loads((demo / "library.json").read_text(encoding="utf-8")), *in_flight]:
        wanted = squash(f"{track['artist']} - {track['title']}")
        # A file's name often carries more than the title ("Happy (From "Despicable Me 2")"): the song's name starts with it.
        keys = list(dict.fromkeys(key for song, key in by_song if song.startswith(wanted)))

        if track["videoId"] == real_id:
            keys = [real_key]

        cover = cover_of(keys, data / "art")

        if cover is None:
            skip.append(track["videoId"])
            continue

        (covers / f"{track['videoId']}.jpg").write_bytes(cover)

    if not real_song(real_id, real_key, real / real_id):
        print("the real files of the page shots' song are not there; the demo has silence for it")

    return {"covers": "real", "skip": skip}


def copy_repo(to: Path) -> None:
    """The sources without git history, bin and obj: builds happen here, never in the repo."""
    shutil.copytree(ROOT, to, ignore=shutil.ignore_patterns(".git", "bin", "obj", "node_modules", ".vs"))


def is_listening() -> bool:
    try:
        urllib.request.urlopen(URL, timeout=2)
    except urllib.error.HTTPError:
        return True
    except OSError:
        return False
    return True


def wait_ready(app: subprocess.Popen) -> None:
    deadline = time.monotonic() + 180

    while time.monotonic() < deadline:
        if app.poll() is not None:
            sys.exit(f"crateside exited with {app.returncode} before it was ready")

        try:
            if urllib.request.urlopen(f"{URL}/tracks", timeout=10).status == 200:
                return
        except OSError:
            time.sleep(1)

    sys.exit("crateside was not ready in three minutes")


def settle(page: Page, path: str, ready: str) -> None:
    page.goto(f"{URL}/{path}", wait_until="networkidle")
    page.wait_for_selector(ready, timeout=60_000)
    page.wait_for_timeout(2_500)
    page.evaluate("document.querySelectorAll('details').forEach(d => d.open = true)")
    page.wait_for_timeout(500)


def shoot(page: Page, name: str, clip: dict | None = None) -> None:
    page.screenshot(path=str(IMAGES / f"{name}.png"), full_page=True, clip=clip)
    print(f"  {name}.png")


def take(page: Page) -> None:
    settle(page, "", "text=Your turn")
    # The full page is 12000 px; the top (what is waiting, what is running) says it, and the library gets its own crop.
    work_end = page.locator("#d-work").evaluate("e => e.getBoundingClientRect().bottom + window.scrollY + 16")
    shoot(page, "dashboard", clip={"x": 0, "y": 0, "width": VIEWPORT["width"], "height": work_end})
    library = page.locator("#d-lib").evaluate(
        "e => ({x: 0, y: e.getBoundingClientRect().top + window.scrollY - 8, width: innerWidth, height: 1100})"
    )
    shoot(page, "dashboard-library", clip=library)

    # The Activity fold, opened, cropped to its own section.
    page.evaluate("const c = document.querySelector('#d-act .chevron'); if (c.textContent.trim() === '▸') c.click();")
    page.wait_for_selector("#d-act .chevron:has-text('▾')")
    page.wait_for_timeout(1000)
    box = page.locator("#d-act").evaluate(
        "e => { const r = e.getBoundingClientRect(); return {x: 0, y: r.top + window.scrollY - 8, width: innerWidth, height: r.height + 16}; }"
    )
    shoot(page, "dashboard-activity", clip=box)

    settle(page, "tracks?filter=All", "text=Rolling in the Deep")
    rows_end = page.evaluate(
        """rows => {
            const all = [...document.querySelectorAll('div.row')];
            const last = all[Math.min(rows, all.length) - 1].getBoundingClientRect();
            return last.bottom + window.scrollY + 8;
        }""",
        TRACK_ROWS,
    )
    shoot(page, "tracks", clip={"x": 0, "y": 0, "width": VIEWPORT["width"], "height": rows_end})

    settle(page, f"song/{FIRST_TRACK}", "text=Why E minor")
    # The player first, while its bar is still where it sticks: playing from a point partway in (not on a grid line),
    # metronome on, the file picker open. Playing stays on while the page is shot, so the bar shows a song in progress.
    # A click on the player's slim waveform plays from there.
    page.wait_for_selector("[data-player] [data-wave]", timeout=60_000)
    bar = page.locator("[data-player] [data-wave]").bounding_box()
    page.mouse.click(bar["x"] + bar["width"] * 0.372, bar["y"] + bar["height"] / 2)
    page.wait_for_timeout(3_000)
    page.click("[data-player] .tog[data-click]")
    page.click("[data-player] button.pick")
    page.wait_for_timeout(600)
    menu_end = page.locator("[data-player] .menu.list").evaluate("e => e.getBoundingClientRect().bottom + window.scrollY + 16")
    shoot(page, "song-player", clip={"x": 0, "y": 0, "width": VIEWPORT["width"], "height": menu_end})
    page.keyboard.press("Escape")
    page.evaluate("document.querySelector('[data-player] .backdrop')?.click()")
    page.click("button.toggle:has-text('Activity')")
    page.wait_for_timeout(500)
    # A full-page shot draws sticky bars (header, player) where the scroll leaves them, mid-page:
    # pin them in place first so each sits once, where it belongs.
    page.evaluate(
        """() => document.querySelectorAll('*').forEach(e => {
            if (getComputedStyle(e).position === 'sticky') e.style.position = 'static';
        })"""
    )
    page.wait_for_timeout(300)
    why = page.locator("text=Why E minor").first.evaluate("e => e.getBoundingClientRect().top + window.scrollY") - 24
    height = page.evaluate("document.documentElement.scrollHeight")
    shoot(page, "song-a-top", clip={"x": 0, "y": 0, "width": VIEWPORT["width"], "height": why})
    shoot(page, "song-b-evidence", clip={"x": 0, "y": why, "width": VIEWPORT["width"], "height": height - why})

    page.set_viewport_size(WIDE)
    settle(page, f"tools?track={quote(TOOLS_SONG)}&lo=-1&hi=0", "text=Re-Pitch")
    shoot(page, "tools-camelot")


def main() -> None:
    if is_listening():
        sys.exit(f"Port {PORT} is already in use; this script only starts its own instance.")

    scratch = Path(tempfile.mkdtemp(prefix="crateside-shots-"))
    app: subprocess.Popen | None = None

    try:
        print("copying the sources")
        source = scratch / "src"
        copy_repo(source)

        print("building crateside")
        run("dotnet", "publish", "src/Crateside/Crateside.csproj", "-c", "Release", "-o", str(scratch / "app"), cwd=source)

        print("writing the demo library")
        covers, real = scratch / "covers", scratch / "real"
        found = real_assets(source / "demo" / "Crateside.Demo", covers, real)
        print(f"covers: {found['covers']}; left out for want of a cover: {found['skip'] or 'none'}")
        run(
            "dotnet", "run", "--project", "demo/Crateside.Demo", "-c", "Release", "--", str(scratch / "library"),
            cwd=source,
            env={**os.environ, "CRATESIDE_DEMO_COVERS": str(covers), "CRATESIDE_DEMO_REAL": str(real), "CRATESIDE_DEMO_SKIP": ",".join(found["skip"])},
        )

        env = {
            **os.environ,
            "Crateside__Paths__DataRoot": str(scratch / "library"),
            "Crateside__Workers__Disabled": "true",
            "Crateside__Queue__Offline": "true",
            "ASPNETCORE_URLS": URL,
            "ASPNETCORE_ENVIRONMENT": "Production",
        }
        app = subprocess.Popen(
            [str(scratch / "app" / "Crateside.exe")],
            cwd=scratch / "app",
            env=env,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
        wait_ready(app)

        print("taking the screenshots")
        IMAGES.mkdir(parents=True, exist_ok=True)

        with sync_playwright() as playwright:
            browser = playwright.chromium.launch(channel="msedge")
            page = browser.new_page(viewport=VIEWPORT, device_scale_factor=2)
            take(page)
            browser.close()
    finally:
        if app is not None and app.poll() is None:
            app.terminate()

            try:
                app.wait(timeout=20)
            except subprocess.TimeoutExpired:
                app.kill()

        shutil.rmtree(scratch, ignore_errors=True)


if __name__ == "__main__":
    main()
