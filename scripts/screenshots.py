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
FIRST_TRACK = "DemoTrack01"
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


def real_assets(demo: Path, covers: Path, excerpts: Path) -> dict:
    """Copies the maintainer's own cover of each demo song, and a short excerpt of the first track's audio, into scratch.

    Reads crateside's kept data (%LOCALAPPDATA%\\crateside) and never writes to it. Without it (anyone else's machine) the
    demo falls back to made-up covers and silence. Returns what it could not find.
    """
    data = Path(os.environ.get("LOCALAPPDATA", "")) / "crateside"
    index_file = data / "source-index.json"
    missing: list[str] = []

    if not index_file.exists():
        return {"covers": "made-up", "missing": missing}

    sources = json.loads(index_file.read_text(encoding="utf-8"))
    by_song = {}

    for entry in sources:
        by_song.setdefault(squash(entry["song"]), []).append(entry)

    # A song whose download is gone still has its cover and a name.
    names = Path(os.environ.get("APPDATA", "")) / "crateside" / "names.json"

    if names.exists():
        for key, name in json.loads(names.read_text(encoding="utf-8")).items():
            by_song.setdefault(squash(name["displayTitle"]), []).append({"videoId": key, "path": ""})

    covers.mkdir()
    excerpts.mkdir()

    # The songs still in flight are written in DemoCast.cs: new("DemoTrack04", "Michael Jackson", "Beat It", ...).
    in_flight = [
        {"videoId": video, "artist": artist, "title": title}
        for video, artist, title in re.findall(
            r'"(DemoTrack\d+)",\s*"([^"]+)",\s*"([^"]+)"', (demo / "DemoCast.cs").read_text(encoding="utf-8")
        )
    ]

    for track in [*json.loads((demo / "library.json").read_text(encoding="utf-8")), *in_flight]:
        found = by_song.get(squash(f"{track['artist']} - {track['title']}"), [])
        keys = [kept_name(entry["videoId"]) for entry in found]
        candidates = [data / "art" / f"{k}.full" for k in keys] + [data / "covers" / f"{k}.mb.jpg" for k in keys]
        cover = next((c for c in candidates if c.exists()), None)

        # The maintainer's stored cover for Kesha - TiK ToK is another song's (Pharrell's "Happy"): leave it out.
        if track["videoId"] == "DemoTrack07":
            cover = None

        if cover is None:
            missing.append(f"{track['artist']} - {track['title']}")
            continue

        shutil.copyfile(cover, covers / f"{track['videoId']}.jpg")

        if track["videoId"] == FIRST_TRACK and (audio := next((Path(e["path"]) for e in found if Path(e["path"]).exists()), None)):
            # 30 s from a third of the way in, as mono at the demo's rate; the demo loops it to the song's length.
            start = track["seconds"] // 3
            run("ffmpeg", "-y", "-loglevel", "error", "-ss", str(start), "-t", "30", "-i", str(audio), "-ac", "1",
                "-ar", "22050", str(excerpts / f"{FIRST_TRACK}.flac"))

    return {"covers": "real", "missing": missing}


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

    settle(page, f"song/{FIRST_TRACK}", "text=Why D major")
    # The player first, while its bar is still where it sticks: metronome on, the file picker open.
    # Playing decodes the file, so the slim waveform draws the audio itself rather than the overview it borrows; stop at once.
    page.click("[data-player] [data-play]")
    page.wait_for_timeout(4_000)
    page.click("[data-player] [data-play]")
    page.wait_for_timeout(500)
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
    why = page.locator("text=Why D major").first.evaluate("e => e.getBoundingClientRect().top + window.scrollY") - 24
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
        covers, excerpts = scratch / "covers", scratch / "excerpts"
        found = real_assets(source / "demo" / "Crateside.Demo", covers, excerpts)
        print(f"covers: {found['covers']}; no stored cover for: {found['missing'] or 'none'}")
        run(
            "dotnet", "run", "--project", "demo/Crateside.Demo", "-c", "Release", "--", str(scratch / "library"),
            cwd=source,
            env={**os.environ, "CRATESIDE_DEMO_COVERS": str(covers), "CRATESIDE_DEMO_EXCERPTS": str(excerpts)},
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
