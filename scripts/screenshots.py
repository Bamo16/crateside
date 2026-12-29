"""Retakes the README's screenshots from the made-up demo library (ADR 0074).

    uv run --no-project --with playwright python scripts/screenshots.py

Builds crateside and the demo generator from a scratch copy of the repo (a build into the repo's own
obj folder would break a crateside someone is running from it), writes a demo library into a scratch folder, starts
crateside on port 5099 against it with no workers, shoots docs/images/*.png in headless Edge,
and stops what it started. It never touches the app on port 5027 or the real data folders.
"""

import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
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
# Demo video id -> crateside's key for the same song in the maintainer's library (never matched by title).
KEYS = ROOT / "scripts" / "screenshot-keys.json"
# The maintainer's running app, only ever read from, and the song of his the page shots show (Taylor Swift - Style): it has a
# kept source, a drums guide, a sung vocal, an instrumental and one warp that every stem agrees on.
MAINTAINER_APP = "http://localhost:5027"
REAL_SONG = (FIRST_TRACK, "hYt5NSjWKds")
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


def source_path(key: str) -> Path | None:
    """The kept full-mix download of a song, from the source index."""
    index = Path(os.environ.get("LOCALAPPDATA", "")) / "crateside" / "source-index.json"

    if not index.exists():
        return None

    for entry in json.loads(index.read_text(encoding="utf-8")):
        if entry.get("videoId") == key and entry.get("location") == "WorkingSet":
            return Path(entry["path"])

    return None


def real_song(demo_id: str, key: str, to: Path) -> bool:
    """Copies the maintainer's own files of one song (its vocal, instrumental, kept source and drums warp guide, each with the
    Live sidecar beside it) into scratch, read-only, for the demo to play and to draw the warp view's lanes from.

    A song filed in the library lists no warp guide through the API, so the drums come from the stem folder's own name for them;
    a kept source with no sidecar of its own takes the instrumental's, which carries the same warp."""
    got = app_get(f"/api/tracks/{quote(key)}")

    if got is None:
        return False

    track = json.loads(got[1])
    files = {stem["label"]: Path(stem["path"]) for stem in track["stems"]}
    drums = Path(track["row"]["warpGuidePath"]) if track["row"]["warpGuidePath"] else None

    if drums is None or not drums.exists():
        drums = Path.home() / "Music" / "Stems" / "Drums" / f"{track['row']['title']} (Drums).flac"

    files["Drums"] = drums

    if (source := source_path(key)) is not None:
        files["Source"] = source

    wanted = {"Vocal - Full": "vocal", "Instrumental - Full": "instrumental", "Source": "source", "Drums": "drums"}

    if any(label not in files or not files[label].exists() for label in wanted):
        return False

    sidecars = {label: Path(f"{files[label]}.asd") for label in wanted}
    sidecars["Source"] = sidecars["Source"] if sidecars["Source"].exists() else sidecars["Instrumental - Full"]

    if not all(sidecar.exists() for sidecar in sidecars.values()):
        return False

    to.mkdir(parents=True)

    for label, role in wanted.items():
        shutil.copyfile(files[label], to / f"{role}.flac")
        shutil.copyfile(sidecars[label], to / f"{role}.flac.asd")

    return True


def upload_cover(key: str, scratch: Path) -> bytes | None:
    """The cover of the song's own upload, for a song the maintainer's app has no picture of: the one StemForge embeds in the
    download of that video, cropped square as crateside does. Downloads through stemforge-cli, never yt-dlp."""
    if shutil.which("stemforge-cli") is None or shutil.which("ffmpeg") is None:
        return None

    folder = scratch / f"upload-{key}"
    folder.mkdir(parents=True)
    picture = folder / "cover.jpg"
    download = subprocess.run(
        ["stemforge-cli", "download", f"https://www.youtube.com/watch?v={key}", "--format", "flac", "--output", str(folder)],
        capture_output=True,
        timeout=600,
    )
    audio = next(folder.glob("*.flac"), None)

    if download.returncode != 0 or audio is None:
        return None

    subprocess.run(
        ["ffmpeg", "-v", "error", "-y", "-i", str(audio), "-an", "-frames:v", "1", "-vf", "crop='min(iw,ih)':'min(iw,ih)'", "-q:v", "2", str(picture)],
        check=False,
    )
    cover = picture.read_bytes() if picture.exists() else None
    shutil.rmtree(folder, ignore_errors=True)

    return cover


def real_assets(demo: Path, covers: Path, real: Path) -> dict:
    """Copies the maintainer's own cover of each demo song, and the real files of the song the page shots show, into scratch.

    A demo song is tied to its track in his library by crateside's key for it (screenshot-keys.json: demo video id to key),
    never by title. Its cover is what his running app serves for that key (/art/<key>), the picture its own pages show; a song it has none for takes the cover of its own upload (upload_cover).
    Reads that app (GET only) and the kept data (%LOCALAPPDATA%\\crateside\\art), and never writes to either. Without them
    (anyone else's machine) the demo falls back to made-up covers and silence. A song with no key, or no cover for its key, is
    returned in `skip`: the demo leaves it out rather than show a grey box.
    """
    data = Path(os.environ.get("LOCALAPPDATA", "")) / "crateside"

    if app_get("/api/tracks") is None and not (data / "art").exists():
        return {"covers": "made-up", "skip": []}

    keys = json.loads(KEYS.read_text(encoding="utf-8"))
    covers.mkdir()

    # The songs still in flight are written in DemoCast.cs: new("DemoTrack04", "Michael Jackson", "Beat It", ...).
    in_flight = re.findall(r'"(DemoTrack\d+)",\s*"[^"]+",\s*"[^"]+"', (demo / "DemoCast.cs").read_text(encoding="utf-8"))
    skip: list[str] = []

    for video in [*(track["videoId"] for track in json.loads((demo / "library.json").read_text(encoding="utf-8"))), *in_flight]:
        cover = cover_of([keys[video]], data / "art") if video in keys else None

        if cover is None and video in keys:
            cover = upload_cover(keys[video], covers.parent)

        if cover is None:
            skip.append(video)
            continue

        (covers / f"{video}.jpg").write_bytes(cover)

    if not real_song(*REAL_SONG, real / REAL_SONG[0]):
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


def dump_song_texts(page: Page, to: Path) -> None:
    """The visible text of the demo's song page and of the maintainer's page for the same song, every <details> open, for
    comparing them (CRATESIDE_SHOTS_TEXT=<folder>)."""
    to.mkdir(parents=True, exist_ok=True)

    for name, base, song in (("demo", URL, FIRST_TRACK), ("real", MAINTAINER_APP, REAL_SONG[1])):
        page.goto(f"{base}/song/{song}", wait_until="networkidle")
        page.wait_for_timeout(5_000)
        page.evaluate("document.querySelectorAll('details').forEach(d => d.open = true)")
        page.wait_for_timeout(800)
        (to / f"{name}.txt").write_text(page.inner_text("body"), encoding="utf-8", newline="\n")


def take(page: Page) -> None:
    settle(page, "", "text=Your turn")
    # The full page is 12000 px; the top (what is waiting, what is running) says it, and the library gets its own crop.
    work_end = page.locator("#d-work").evaluate("e => e.getBoundingClientRect().bottom + window.scrollY + 16")
    shoot(page, "dashboard", clip={"x": 0, "y": 0, "width": VIEWPORT["width"], "height": work_end})
    # From the library's heading to the end of the Loudness adjustments block, which the crop must hold whole.
    library = page.locator("#d-lib").evaluate(
        """e => {
            const top = e.getBoundingClientRect().top + window.scrollY - 8;
            const end = document.querySelector('#p-loud').getBoundingClientRect().bottom + window.scrollY + 16;
            return {x: 0, y: top, width: innerWidth, height: end - top};
        }"""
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

    settle(page, f"song/{FIRST_TRACK}", "#evidence-why")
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
    why = page.locator("#evidence-why").first.evaluate("e => e.getBoundingClientRect().top + window.scrollY") - 24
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

            if text_to := os.environ.get("CRATESIDE_SHOTS_TEXT"):
                dump_song_texts(page, Path(text_to))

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
