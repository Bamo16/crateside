// What the playback modules share: constants, the plot's arithmetic, formatting and the remembered settings.

export const SNAP = 1e-6;
// How far ahead of the audio clock the clicks are queued. The queue is filled from a timer on the main
// thread, and a beat the timer reaches only after its time has passed is never heard, so this has to
// outlast the longest stall a redraw or a throttled tab can cause.
export const LOOKAHEAD = 1.2;
export const START_DELAY = 0.06;
// How far ahead of the audio clock a switch between files is scheduled: the new file starts exactly where the old one is stopped.
export const SWITCH_DELAY = 0.03;
export const MIN_WINDOW_SECONDS = 4;
// One zoom step, and how far the wheel must turn (in pixels of deltaY) for one.
export const ZOOM_STEP = 1.5;
export const WHEEL_PER_STEP = 100;
// A pan notch of 100 moves the view by 1/8 of its width.
export const WHEEL_PER_PAN = 800;
export const WHEEL_SETTLE_MS = 150;
// The beat grid: the fewest pixels between two lines at each density (GridLines.MinPixels in C#).
export const GRID_MIN_PIXELS = { wide: 64, medium: 36, narrow: 20 };
export const DRAG_THRESHOLD = 3;
// Where a click on the ruler or the waveform lands, in quarter-note beats; "bar" is a whole bar, null is exactly where clicked.
export const QUANTIZE = { none: null, quarter: 1, bar: "bar", bars2: 2, bars4: 4, bars8: 8 };
// The overview's window is never drawn narrower than this: two handles with a body to grab between them.
export const OVERVIEW_MIN_PIXELS = 28;
export const SETTINGS_KEY = "crateside.playback";
// The music is leveled to this loudness (LUFS) and never raised, so the click, at full scale on top,
// stays clear of a loud master; a file with no reading is lowered by the fallback instead.
export const MUSIC_TARGET_LUFS = -18;
export const MUSIC_FALLBACK_DB = -6;

export const clamp = (value, low, high) => Math.min(high, Math.max(low, value));

// What the rows are drawn with while the window is dragged (WarpView.razor's constants and helpers).
export const COLUMNS = 832;
export const PLOT_PIXELS = 832;
export const FLAG_ROOM = 9;
export const xOf = (view, at) => ((at - view.from) / (view.to - view.from)) * 100;
export const clampX = (view, at) => clamp(xOf(view, at), 0, 100);
// The classes of a band that runs on past the view, where it has no edge to draw.
export const openEnds = (view, { start, end }) => `${xOf(view, start) < 0 ? " open-left" : ""}${xOf(view, end) > 100 ? " open-right" : ""}`;
export const pct = (value) => String(Math.round(value * 1000) / 1000);
export const px = (pixels) => (pixels / PLOT_PIXELS) * 100;
export const escapeHtml = (text) => String(text).replace(/[&<>"]/g, (char) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[char]);


export const two = (value) => String(value).padStart(2, "0");

export function clock(at, hundredths) {
    const whole = Math.max(0, hundredths ? at : Math.floor(at));
    const minutes = Math.floor(whole / 60);

    return hundredths
        ? `${minutes}:${two(Math.floor(whole % 60))}.${two(Math.floor((whole % 1) * 100))}`
        : `${minutes}:${two(Math.floor(whole % 60))}`;
}

export function readSettings() {
    try {
        return JSON.parse(localStorage.getItem(SETTINGS_KEY) ?? "{}");
    } catch {
        return {};
    }
}

export function writeSettings(settings) {
    try {
        localStorage.setItem(SETTINGS_KEY, JSON.stringify(settings));
    } catch {
        // Private windows and blocked site data keep nothing; the page works without.
    }
}

// A decoded file's peaks, both channels as one, at the canvas's size in CSS pixels.
export function drawPeaks(canvas, buffer, across, down) {
    const width = Math.max(1, Math.floor(across));
    const height = Math.max(1, Math.floor(down));

    canvas.width = width;
    canvas.height = height;

    const context = canvas.getContext("2d");
    const channels = Array.from({ length: buffer.numberOfChannels }, (_, i) => buffer.getChannelData(i));
    const per = buffer.length / width;

    context.clearRect(0, 0, width, height);
    context.fillStyle = "rgba(236, 231, 220, 0.5)";

    for (let x = 0; x < width; x++) {
        let peak = 0;

        for (const data of channels) {
            const stride = Math.max(1, Math.floor(per / 64));

            for (let i = Math.floor(x * per); i < Math.min(data.length, Math.floor((x + 1) * per)); i += stride)
                peak = Math.max(peak, Math.abs(data[i]));
        }

        const half = Math.max(0.5, Math.min(1, peak) * (height / 2 - 2));

        context.fillRect(x, height / 2 - half, 1, half * 2);
    }
}
