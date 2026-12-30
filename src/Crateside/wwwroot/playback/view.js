// The warp view's own parts: the playhead, seeking by click, the grid pick, the right-click menu and the zoom keys.

import { QUANTIZE, ZOOM_STEP, clamp, clock, drawPeaks, writeSettings } from "./shared.js";

// A press on the clip-start grip that moves less than this is a click.
const GRIP_CLICK_PX = 4;

export const View = (Base) =>
    class extends Base {
        // The warp view has drawn: put back everything that lives on the elements it drew.
        // While the window is still moving, or a newer one is waiting to be sent, the server's rows are for an older window: the drawn ones stay.
        viewRendered() {
            const moving = Boolean(this.wheel || this.drag?.moved || this.view?.pending);

            this.stopLive();
            this.findViewElements();
            this.layoutField();
            this.paintWindow();
            this.paintFollow();
            this.paintViewControls();
            this.paintLanes();
            this.copyShape();

            if (moving) {
                this.liveShown = null;
                this.paintLive();
            }
        }

        paintPlayhead(given) {
            const at = given ?? (this.playing ? this.position() : this.parked);
            const { head, overviewHead, goto } = this.els;
            const { start, end } = this.window;

            // A file that is not lined up has no place on the mix's timeline.
            if (this.loose) {
                if (head)
                    head.hidden = true;

                if (overviewHead)
                    overviewHead.style.display = "none";

                if (goto)
                    goto.hidden = true;

                return;
            }

            if (overviewHead) {
                overviewHead.style.display = "";

                if (this.duration > 0)
                    overviewHead.style.left = `${clamp(at / this.duration, 0, 1) * 100}%`;
            }

            const inside = at >= start - 1e-3 && at <= end + 1e-3;

            if (head) {
                const ratio = window.devicePixelRatio || 1;
                const across = this.fieldBox?.width ?? 0;
                const x = Math.round((((at - start) / (end - start)) * across - 0.5) * ratio) / ratio;

                // The line and its head ride one transform on whole device pixels, so they never round apart.
                head.hidden = !inside;
                head.style.transform = `translate3d(${x}px,0,0)`;
            }

            if (goto) {
                const outside = !inside && !this.isWhole();

                goto.hidden = !outside;

                if (outside) {
                    const label = this.grid ? `Go to the playhead · bar ${this.grid.barAt(at)}` : `Go to the playhead · ${clock(at)}`;

                    if (goto.textContent !== label)
                        goto.textContent = label;
                }
            }
        }

        paintPlayWindow(at) {
            for (const button of this.view?.root.querySelectorAll("[data-play-window]") ?? []) {
                const [start, end] = [Number(button.dataset.start), Number(button.dataset.end)];
                const playingIt = this.playing && at >= start - 1e-3 && at < end;
                const label = button.querySelector(".pw-label");

                if (label && label.textContent !== (playingIt ? "Pause" : "Play window"))
                    label.textContent = playingIt ? "Pause" : "Play window";

                button.dataset.on = playingIt ? "1" : "0";
            }
        }

        findViewElements() {
            const root = this.view?.root;

            Object.assign(this.els, {
                overview: root?.querySelector("[data-overview]"),
                field: root?.querySelector("[data-field]"),
                head: root?.querySelector("[data-playhead]"),
                seekLine: root?.querySelector("[data-seekline]"),
                overviewHead: root?.querySelector("[data-overview-head]"),
                readout: root?.querySelector("[data-readout]"),
                goto: root?.querySelector("[data-goto]"),
                earlier: root?.querySelector("[data-earlier]"),
                later: root?.querySelector("[data-later]"),
                hint: root?.querySelector("[data-view-hint]"),
                braces: root?.querySelector("[data-braces]"),
                overviewLoop: root?.querySelector("[data-overview-loop]"),
            });
            this.judging = Boolean(root?.querySelector(".ruler.dragging"));
        }

        layoutField() {
            const { field, head } = this.els;
            const root = this.view?.root;
            const grid = root?.querySelector(".grid");
            const ruler = grid?.querySelector(".ruler");

            if (!field || !grid || !ruler)
                return;

            const bottoms = [...grid.querySelectorAll(".lane > .plot, .key-strip, .chord-strip, .tempo-line, .off-line")];
            // Fractional boxes, not offsetTop and its kin: those round, and the live rows would sit a part-pixel off the rows they cover.
            const parent = ruler.offsetParent ?? grid;
            const origin = parent.getBoundingClientRect();
            const box = ruler.getBoundingClientRect();
            const last = bottoms.reduce((best, element) => Math.max(best, element.getBoundingClientRect().bottom), box.bottom);
            const [left, top] = [box.left - origin.left - parent.clientLeft, box.top - origin.top - parent.clientTop];

            field.style.left = `${left}px`;
            field.style.width = `${box.width}px`;
            field.style.top = `${top}px`;
            field.style.height = `${last - box.top}px`;
            this.fieldBox = { top, width: box.width, height: last - box.top };

            if (head)
                head.hidden = false;
        }

        paintLanes() {
            // Lit on the file that sounds; while stopped, on the one picked.
            const lit = this.playing ? this.bufferId : this.fileId;

            for (const speaker of this.view?.root.querySelectorAll("[data-speak]") ?? []) {
                const on = speaker.dataset.speak === lit;

                const busy = Boolean(this.loading) && speaker.dataset.speak === this.fileId;

                speaker.classList.toggle("on", on);
                speaker.classList.toggle("busy", busy);
                speaker.setAttribute("aria-pressed", String(on));
                speaker.setAttribute("aria-busy", String(busy));
            }
        }

        plotTime(event, element) {
            const box = element.getBoundingClientRect();
            const { start, end } = this.window;

            return start + clamp((event.clientX - box.left) / box.width, 0, 1) * (end - start);
        }

        onViewMove(event) {
            if (this.drag)
                return this.onOverviewMove(event);

            if (this.braceDrag)
                return;

            const target = event.target;

            if (target.closest("[data-overview]"))
                return this.hoverOverview(event);

            if (target.closest(".ruler.dragging, .jtag, .edge, .notch.grip"))
                return this.hideSeekLine();

            const row = target.closest(".ruler:not(.dragging), .lane .plot");

            if (row) {
                this.showSeekLine(this.quantized(this.plotTime(event, row)), 0, this.fieldBox?.height ?? 0);
            } else {
                this.hideSeekLine();
            }
        }

        showSeekLine(at, top, height) {
            const line = this.els.seekLine;

            if (!line)
                return;

            const { start, end } = this.window;

            line.hidden = false;
            line.style.left = `${((at - start) / (end - start)) * 100}%`;
            line.style.top = `${top}px`;
            line.style.height = `${height}px`;
        }

        hideSeekLine() {
            if (this.els.seekLine)
                this.els.seekLine.hidden = true;

            this.clearHover();
        }

        onViewClick(event) {
            const target = event.target;

            if (target.closest("[data-earlier]"))
                return this.pan(-1);

            if (target.closest("[data-zoom-in]"))
                return this.zoomBy(1 / ZOOM_STEP);

            if (target.closest("[data-zoom-out]"))
                return this.zoomBy(ZOOM_STEP);

            if (target.closest("[data-grid]"))
                return this.setGridDensity(target.closest("[data-grid]").dataset.grid);

            if (target.closest("[data-step]"))
                return this.setBarStep(target.closest("[data-step]").dataset.step);

            if (target.closest("[data-later]"))
                return this.pan(1);

            if (target.closest("[data-loop-view]"))
                return this.loopTheView();

            if (target.closest("[data-loop]"))
                return this.setLoop(!this.loopOn);

            if (target.closest("[data-brace]"))
                return;

            if (target.closest("[data-follow]"))
                return this.setFollow(target.closest("[data-follow]").dataset.follow);

            if (target.closest("[data-goto]")) {
                this.resumeFollow();
                this.followIntoViewForce(this.playing ? this.position() : this.parked);

                return;
            }

            if (target.closest("[data-overview]"))
                return;

            // The clip-start grip: a click that never became a drag plays from the clip start, as a click on the ruler there would.
            const grip = target.closest(".notch.grip:not(.ghost)");

            if (grip) {
                const down = this.gripDown;
                const seconds = Number(grip.dataset.seconds);

                this.gripDown = null;

                if (down && Math.hypot(event.clientX - down.x, event.clientY - down.y) < GRIP_CLICK_PX && grip.dataset.seconds && Number.isFinite(seconds))
                    this.seek(seconds, { play: true });

                return;
            }

            if (target.closest(".jtag, .edge, button, a, input, select"))
                return;

            // The ruler plays from where it is clicked, as Live's scrub area does; the waveform only moves the playhead.
            const ruler = target.closest(".ruler:not(.dragging)");
            const row = ruler ?? target.closest(".lane .plot");

            if (row)
                this.seek(this.quantized(this.plotTime(event, row)), { play: Boolean(ruler) });
        }

        // The time a click at <at> lands on under the Snap pick: the grid line at or before it, or exactly there with no grid.
        quantized(at) {
            const pick = this.settings.quantize in QUANTIZE ? this.settings.quantize : "bar";
            const step = QUANTIZE[pick];

            if (!this.grid || step === null)
                return at;

            if (step === "bar")
                return this.snaps()[this.floorIndex(at)];

            if (pick.startsWith("bars"))
                return Math.max(0, this.grid.startOf(Math.floor(this.grid.indexAt(at) / step) * step));

            return Math.max(0, this.grid.secondsAt(Math.floor(this.grid.beatAt(at) / step + 1e-6) * step));
        }

        playWindow(button) {
            const [start, end] = [Number(button.dataset.start), Number(button.dataset.end)];
            const file = button.dataset.file;

            if (button.dataset.on === "1")
                return this.pause();

            if (this.loopOn) {
                // The loop is the bars the reading covers, outward to whole bars.
                const snaps = this.snaps();
                const first = this.floorIndex(start);
                const last = Math.max(first + 1, snaps.findIndex((point) => point >= end - 1e-6));

                this.loop = { start: snaps[first], end: snaps[last < 0 ? snaps.length - 1 : last] };
                this.paintLoop();
            }

            const until = this.loopOn ? null : { start, end };

            this.until = null;

            if (file && file !== this.fileId && this.fileOf(file)) {
                this.selectFile(file, { at: start, play: true });
            } else if (this.loose) {
                this.returnToLined(start, { play: true });
            } else {
                this.followIntoView(start);
                this.parked = start;
                this.until = until;

                if (this.playing)
                    this.begin(start);
                else
                    this.play();
            }

            // Set after a change of file, which begins only once the file is decoded.
            this.until = until;
        }

        paintPlayWindow() {
            for (const button of document.querySelectorAll("[data-play-window]")) {
                const [start, end] = [Number(button.dataset.start), Number(button.dataset.end)];
                const at = this.playing ? this.position() : this.parked;
                const playingIt = this.until
                    ? this.until.start === start && this.until.end === end && Boolean(this.playing || this.wantPlay)
                    : this.loopOn && this.playing && at >= start - 1e-3 && at < end;
                const on = playingIt ? "1" : "0";

                if (button.dataset.on === on)
                    continue;

                const label = button.querySelector(".pw-label");

                if (label)
                    label.textContent = playingIt ? "Pause" : label.dataset.idle;

                if (button.dataset.name)
                    button.setAttribute("aria-label", `${playingIt ? "Pause" : "Play"} ${button.dataset.name}`);

                button.dataset.on = on;
            }
        }

        // Before stems the warp view draws the mix from what the player has decoded, so nothing is read or decoded twice.
        paintSourceWave() {
            const lane = this.view?.root.querySelector("[data-source-wave]");
            const canvas = lane?.querySelector("canvas");
            const entry = canvas && this.cache.get("mix");

            if (!entry || !canvas.clientWidth)
                return;

            const size = `${canvas.clientWidth}x${canvas.clientHeight}`;

            if (canvas.dataset.drawn === size)
                return;

            drawPeaks(canvas, entry.buffer, canvas.clientWidth, canvas.clientHeight);
            canvas.dataset.drawn = size;
            lane.querySelector("[data-reading]")?.setAttribute("hidden", "");
        }

        // Snap and Loop live in the warp view's toolbar; their state is painted from the engine's.
        paintViewControls() {
            const root = this.view?.root;

            if (!root)
                return;

            const snap = root.querySelector("[data-quantize]");
            const loop = root.querySelector("[data-loop]");

            if (snap)
                snap.value = this.settings.quantize in QUANTIZE ? this.settings.quantize : "bar";

            if (loop) {
                loop.disabled = this.files.length === 0 || this.loose;
                loop.setAttribute("aria-pressed", String(this.loopOn));
                loop.classList.toggle("on", this.loopOn);
            }
        }

        onViewInput(event) {
            if (!event.target.matches("[data-quantize]"))
                return;

            this.settings.quantize = event.target.value;
            writeSettings(this.settings);
        }

        // The grid's density, remembered like the player's settings; the server redraws its rows, a drag's live rows follow.
        setGridDensity(density) {
            this.settings.grid = density;
            writeSettings(this.settings);
            this.liveShown = null;

            for (const button of this.view?.root.querySelectorAll("[data-grid]") ?? []) {
                button.setAttribute("aria-pressed", String(button.dataset.grid === density));
                button.setAttribute("aria-checked", String(button.dataset.grid === density));
            }

            this.view?.dotnet.invokeMethodAsync("SetGridDensity", density).catch(() => {});

            if (this.liveLayers)
                this.paintLive();
        }

        // How far the edit bar's Bar buttons move bar 1, remembered like the grid; the server words the buttons.
        setBarStep(step) {
            this.settings.barStep = step;
            writeSettings(this.settings);
            this.view?.dotnet.invokeMethodAsync("SetBarStep", step).catch(() => {});
        }

        // The right-click menu replaces the browser's over the warp rows, and stays inside the viewport.
        onViewMenu(event) {
            const menu = this.view?.root.querySelector("[data-warp-menu]");

            if (!menu || !event.target.closest(".grid"))
                return;

            event.preventDefault();
            menu.hidden = false;
            menu.style.left = `${Math.max(8, Math.min(event.clientX, window.innerWidth - menu.offsetWidth - 8))}px`;
            menu.style.top = `${Math.max(8, Math.min(event.clientY, window.innerHeight - menu.offsetHeight - 8))}px`;
        }

        hideViewMenu() {
            const menu = this.view?.root.querySelector("[data-warp-menu]");

            if (menu)
                menu.hidden = true;
        }

        // + and - zoom about the playhead when it is in the window, else the centre; Ctrl keeps the browser's page zoom.
        onZoomKey(event) {
            if (event.key === "Escape")
                return this.hideViewMenu();

            const zoomIn = event.key === "+" || event.key === "=";

            if ((!zoomIn && event.key !== "-") || event.ctrlKey || event.altKey || event.metaKey || !this.view || this.duration <= 0)
                return;

            if (event.target.closest?.("input:not([type=range]), textarea, select, [contenteditable]"))
                return;

            event.preventDefault();
            this.zoomBy(zoomIn ? 1 / ZOOM_STEP : ZOOM_STEP);
        }
    };
