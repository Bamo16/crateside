// Loading, playing and the click: decoded files through Web Audio, the click scheduled on the same clock (ADR 0094).
// A file is kept once decoded and played from memory; an added source is laid out on the mix's timeline (ADR 0124).

import { LOOKAHEAD, START_DELAY, SWITCH_DELAY, MUSIC_TARGET_LUFS, MUSIC_FALLBACK_DB, clamp } from "./shared.js";
import { DecodedCache } from "./cache.js";
import { SOUNDS } from "./sounds.js";

export const AudioEngine = (Base) =>
    class extends Base {
        ctx = null;
        master = null;
        music = null;
        musicDb = MUSIC_FALLBACK_DB;
        // What sounds: the decoded file of `bufferId`, laid out on the timeline when it is an added source.
        buffer = null;
        bufferId = null;
        // The pick being loaded, if any; `fileId` is what the picker shows, `bufferId` what is heard.
        loading = null;
        pick = null;
        failure = null;
        wantPlay = false;
        playing = false;
        parked = 0;

        // The stretch a window's button is playing, until anything else moves or stops the playback.
        until = null;
        session = null;
        scheduler = null;
        clickOn = false;
        // What every queued click plays into: its gain is the metronome's level, and cutting it loose silences the queue.
        clickBus = null;
        cache = new DecodedCache();
        jobs = new Map();
        generation = 0;
        // A file that is not lined up plays from its own 0:00 with no grid; the mix's place is kept for the way back.
        loose = false;
        timelinePos = 0;
        lastLined = null;
        defaultId = null;

        ensureContext() {
            if (this.ctx && this.ctx.state !== "closed")
                return;

            this.ctx = new AudioContext({ latencyHint: "interactive" });
            this.master = this.ctx.createGain();
            this.master.gain.value = this.settings.volume;
            this.master.connect(this.ctx.destination);
            this.music = this.ctx.createGain();
            this.music.connect(this.master);
        }

        fileOf(id) {
            return this.files.find((file) => file.id === id);
        }

        // How long what plays is: the timeline, or a loose file's own length.
        span() {
            return this.loose ? (this.buffer?.duration ?? 0) : this.duration;
        }

        // Forgets every decoded file, and any still being decoded.
        forgetFiles() {
            this.generation++;
            this.cache.clear();
            this.jobs.clear();
            this.pick = null;
            this.loose = false;
            this.timelinePos = 0;
            this.lastLined = null;
        }

        urlOf(id) {
            return `audio/${encodeURIComponent(this.trackKey)}/${encodeURIComponent(id)}`;
        }

        // The fetch and decode of a file, started once.
        fetchEntry(file) {
            if (this.jobs.has(file.id))
                return this.jobs.get(file.id);

            this.ensureContext();

            const { generation } = this;
            const url = this.urlOf(file.id);
            const measured = fetch(`${url}/loudness`)
                .then((reply) => (reply.ok ? reply.json() : null))
                .then((reading) => (typeof reading?.lufs === "number" ? Math.min(0, MUSIC_TARGET_LUFS - reading.lufs) : MUSIC_FALLBACK_DB))
                .catch(() => MUSIC_FALLBACK_DB);
            const promise = (async () => {
                const response = await this.fetchAudio(url);
                const stamp = `${response.headers.get("last-modified")}|${response.headers.get("content-length")}`;
                const buffer = await this.ctx
                    .decodeAudioData(await response.arrayBuffer())
                    .catch(() => Promise.reject(new Error("the file could not be read as audio.")));
                const musicDb = await Promise.race([measured, new Promise((resolve) => setTimeout(resolve, 20000, MUSIC_FALLBACK_DB))]);

                if (generation !== this.generation)
                    return { buffer, stamp, musicDb, aligned: null };

                const entry = this.cache.put(file.id, { buffer, stamp, musicDb });

                this.cache.evict([file.id, this.bufferId, this.fileId]);

                if (file.id === this.fileId)
                    this.drawWave();

                return entry;
            })();

            this.jobs.set(file.id, promise);
            promise
                .catch(() => {})
                .finally(() => {
                    if (this.jobs.get(file.id) === promise)
                        this.jobs.delete(file.id);
                });

            return promise;
        }

        // Whether the file on disk is still the one that was decoded: a one-byte range answers with its modified time and size.
        async isCurrent(id, entry) {
            try {
                const reply = await fetch(this.urlOf(id), { headers: { Range: "bytes=0-0" } });

                if (!reply.ok)
                    return false;

                const total = reply.headers.get("content-range")?.split("/")[1] ?? reply.headers.get("content-length");

                return `${reply.headers.get("last-modified")}|${total}` === entry.stamp;
            } catch {
                // Crateside did not answer; the copy held is the best there is.
                return true;
            }
        }

        // Decodes the files a first look would want: the default, as the page opens.
        prefetch() {
            const file = this.fileOf(this.fileId);

            if (!file || this.cache.get(file.id) || this.jobs.has(file.id) || this.loading || this.failure)
                return;

            this.fetchEntry(file).catch(() => {});
        }

        // Asked up to three times: a server that has just come back, or is reading its rows again, answers
        // the first. Only a 404 that stands says the file is gone; any other failure says crateside did not answer.
        async fetchAudio(url) {
            let last = null;

            for (let attempt = 0; attempt < 3; attempt++) {
                if (attempt > 0)
                    await new Promise((resolve) => setTimeout(resolve, 600 * attempt));

                try {
                    const response = await fetch(url);

                    if (response.ok)
                        return response;

                    last = response;

                    if (response.status < 500 && response.status !== 404)
                        break;
                } catch {
                    last = null;
                }
            }

            if (last?.status === 404) {
                const problem = await last.json().catch(() => null);

                throw new Error(problem?.detail ?? "the file moved or is gone; try again in a moment.");
            }

            throw new Error(last ? `crateside answered ${last.status}; try again in a moment.` : "crateside did not answer; try again in a moment.");
        }

        // The decoded file as it sounds: an added source laid on the mix's timeline, silent where it does not cover it and
        // cut where the mix is not (a copy in memory; the file is never touched).
        playable(file, entry) {
            if (!file.lined || !file.added)
                return entry.buffer;

            const { buffer } = entry;
            const timeline = this.duration > 0 ? this.duration : Math.max(0, file.offset) + buffer.duration;

            if (entry.aligned && entry.aligned.offset === file.offset && Math.abs(entry.aligned.buffer.duration - timeline) < 1e-3)
                return entry.aligned.buffer;

            const rate = buffer.sampleRate;
            const length = Math.max(1, Math.round(timeline * rate));
            const shift = Math.round(file.offset * rate);
            const laid = this.ctx.createBuffer(buffer.numberOfChannels, length, rate);

            for (let channel = 0; channel < buffer.numberOfChannels; channel++) {
                const from = Math.max(0, -shift);
                const to = Math.max(0, shift);
                const count = Math.min(buffer.length - from, length - to);

                if (count > 0)
                    laid.copyToChannel(buffer.getChannelData(channel).subarray(from, from + count), channel, to);
            }

            entry.aligned = { buffer: laid, offset: file.offset };

            return laid;
        }

        async play() {
            if (!this.fileId || this.playing)
                return;

            this.wantPlay = true;

            if (this.loading)
                return;

            if (this.bufferId !== this.fileId || !this.buffer)
                return this.selectFile(this.fileId, { force: true });

            await this.ctx.resume();
            this.begin(this.parked);
        }

        pause() {
            this.wantPlay = false;
            this.until = null;

            if (this.playing) {
                this.parked = this.position();
                this.stopAudio();
                this.playing = false;
                this.emit();
            }
        }

        toggle() {
            if (!this.files.length)
                return;

            if (this.playing || this.wantPlay)
                this.pause();
            else
                this.play();
        }

        begin(at) {
            this.stopAudio();
            this.startSession(at, this.ctx.currentTime + START_DELAY, null);
        }

        // Starts the sounding file at `at` when the audio clock reaches `when`; `carry` is a session whose clicks go on.
        startSession(at, when, carry) {
            const start = clamp(at, 0, this.buffer.duration - 0.001);
            const source = this.ctx.createBufferSource();
            const level = this.ctx.createGain();

            source.buffer = this.buffer;
            level.gain.value = 10 ** (this.musicDb / 20);
            source.connect(level);
            level.connect(this.music);

            // Started past the loop's end, it plays on to the end of the file.
            if (this.loopOn && this.loop && !this.loose && start < this.loop.end - 0.001) {
                source.loop = true;
                source.loopStart = this.loop.start;
                source.loopEnd = Math.min(this.loop.end, this.buffer.duration);
            }

            source.onended = () => {
                if (this.session?.source === source && !source.loop) {
                    this.parked = this.until?.end ?? 0;
                    this.until = null;
                    this.playing = false;
                    this.session = null;
                    this.stopClicks();
                    this.emit();
                }
            };
            source.start(when, start);

            // A window's play ends where the window does, on the audio clock, so a hidden tab stops there too.
            if (this.until && !source.loop && start < this.until.end)
                source.stop(when + (this.until.end - start));

            this.session = {
                source,
                ctxStart: when,
                mediaStart: start,
                loop: source.loop ? { start: source.loopStart, end: source.loopEnd } : null,
                scheduledTo: carry?.scheduledTo ?? when,
                clicks: carry?.clicks ?? new Set(),
                // The clicks scheduled and not yet heard, for the beat light.
                beats: carry?.beats ?? [],
            };
            this.playing = true;
            this.wantPlay = false;
            this.ensureScheduler();
            this.emit();
        }

        stopAudio() {
            if (this.session) {
                const { source } = this.session;

                source.onended = null;

                try {
                    source.stop();
                } catch {
                    // Never started, or already over.
                }

                this.stopClicks();
                this.session = null;
            }

            if (this.scheduler) {
                clearInterval(this.scheduler);
                this.scheduler = null;
            }
        }

        stopClicks() {
            for (const node of this.session?.clicks ?? []) {
                try {
                    node.stop();
                } catch {
                    // Already over.
                }
            }

            this.session?.clicks.clear();
            this.clickBus?.disconnect();
            this.clickBus = null;

            if (this.session)
                this.session.beats.length = 0;
        }

        position() {
            if (!this.playing || !this.session)
                return this.parked;

            return this.mediaAfter(this.ctx.currentTime - this.session.ctxStart - (this.ctx.outputLatency || 0));
        }

        // Where the file is, that long into the session.
        mediaAfter(elapsed) {
            const { mediaStart, loop } = this.session;
            const media = mediaStart + Math.max(0, elapsed);

            if (!loop || media < loop.end)
                return Math.min(media, this.buffer.duration);

            return loop.start + ((media - loop.end) % (loop.end - loop.start));
        }

        // A change to the loop while the music plays: the source keeps playing and takes the new ends, so nothing is heard of it.
        retuneLoop() {
            if (!this.playing || !this.session || this.loose)
                return;

            const { session } = this;
            const now = this.ctx.currentTime;
            const latency = this.ctx.outputLatency || 0;

            if (now > session.ctxStart) {
                session.mediaStart = this.mediaAfter(now - session.ctxStart) - latency;
                session.ctxStart = now - latency;
            }

            const loop = this.loopOn && this.loop ? { start: this.loop.start, end: Math.min(this.loop.end, this.buffer.duration) } : null;

            if (loop)
                [session.source.loopStart, session.source.loopEnd] = [loop.start, loop.end];

            session.source.loop = Boolean(loop);
            session.loop = loop;
            this.requeueClicks();
        }

        // `own` is a place in the file that sounds; without it a place on the mix's timeline, which a file that is not lined up has none of.
        seek(at, { play = false, own = false } = {}) {
            this.until = null;

            if (this.loose && !own)
                return this.returnToLined(at, { play });

            const target = clamp(at, 0, this.span() || Infinity);

            this.parked = target;

            if (this.playing)
                this.begin(target);
            else if (play)
                this.play();

            if (!this.loose)
                this.followIntoView(target);

            this.paintPlayhead();
        }

        // A click on the warp view's ruler or a lane while a file that is not lined up sounds: back to the last file that is, at that place.
        returnToLined(at, { play = false } = {}) {
            const id = this.lastLined ?? this.defaultId;

            if (id)
                return this.selectFile(id, { at, play });
        }

        // The picker's choice: the file sounding goes on until the new one is decoded, then playback crosses over; the latest pick wins.
        async selectFile(id, { at = null, play = false, force = false } = {}) {
            const file = this.fileOf(id);

            if (!file)
                return;

            if (id === this.fileId && !this.failure && at === null && !force && !play)
                return;

            this.failure = null;

            if (play)
                this.wantPlay = true;

            this.fileId = id;

            const token = (this.pick = {});

            this.loading = null;

            const held = this.cache.get(id);
            let entry = held && (await this.isCurrent(id, held)) ? held : null;

            if (this.pick !== token)
                return;

            if (!entry) {
                this.cache.drop(id);
                this.loading = token;
                this.emit();

                try {
                    entry = await this.fetchEntry(file);
                } catch (error) {
                    if (this.pick !== token)
                        return;

                    this.failure = { id, reason: error.message ?? "the file could not be read." };
                    this.wantPlay = false;
                    this.loading = null;
                    this.fileId = this.bufferId ?? id;
                    this.emit();

                    return;
                }

                if (this.pick !== token)
                    return;

                this.loading = null;
            }

            await this.crossOver(file, entry, at);
            this.emit();
        }

        async crossOver(file, entry, at) {
            const wasLoose = this.loose;
            const loose = !file.lined;
            const playing = this.playing;

            if (loose && !wasLoose)
                this.timelinePos = playing ? this.position() : this.parked;

            const continuing = playing && !loose && !wasLoose && at === null;
            const target = at ?? (loose ? 0 : wasLoose ? this.timelinePos : this.parked);

            this.cache.touch(file.id);

            const previous = this.cache.get(this.bufferId);

            if (!loose && !this.duration)
                this.duration = entry.buffer.duration + Math.max(0, file.offset);

            const buffer = loose ? entry.buffer : this.playable(file, entry);
            const old = this.session;
            const when = this.ctx.currentTime + SWITCH_DELAY;
            const media = continuing ? this.mediaAfter(when - old.ctxStart) : target;

            this.buffer = buffer;
            this.bufferId = file.id;
            this.musicDb = entry.musicDb;
            this.loose = loose;

            if (!loose)
                this.lastLined = file.id;

            if (previous && previous !== entry)
                previous.aligned = null;

            if (!loose && this.window.end <= 0)
                this.window = { start: 0, end: this.duration };

            if (continuing) {
                const carry = { clicks: old.clicks, beats: old.beats, scheduledTo: old.scheduledTo };

                old.source.onended = null;

                try {
                    old.source.stop(when);
                } catch {
                    // Already over.
                }

                this.startSession(media, when, carry);
            } else if (playing || this.wantPlay) {
                if (!playing)
                    await this.ctx.resume();

                this.begin(media);
            } else {
                this.parked = media;
            }

            this.cache.evict([file.id, this.fileId]);
            this.syncPlayer();
            this.drawWave();
        }

        retry() {
            const id = this.failure?.id ?? this.fileId;

            this.failure = null;
            this.emit();
            this.selectFile(id, { force: true, play: true });
        }

        ensureScheduler() {
            if (this.scheduler)
                clearInterval(this.scheduler);

            this.scheduler = setInterval(() => this.scheduleClicks(), 25);
            this.scheduleClicks();
        }

        segmentAt(at) {
            const { ctxStart, mediaStart, loop } = this.session;
            const end = loop ? loop.end : this.buffer.duration;
            const first = end - mediaStart;

            if (!loop || at - ctxStart < first)
                return { ctx0: ctxStart, a: mediaStart, b: end };

            const length = loop.end - loop.start;
            const n = Math.floor((at - ctxStart - first) / length);

            return { ctx0: ctxStart + first + n * length, a: loop.start, b: loop.end };
        }

        scheduleClicks() {
            if (!this.playing || !this.session || !this.clickOn || !this.grid || this.loose) {
                if (this.session)
                    this.session.scheduledTo = Math.max(this.session.scheduledTo, this.ctx.currentTime);

                return;
            }

            const now = this.ctx.currentTime;
            const horizon = now + LOOKAHEAD;
            const session = this.session;

            session.scheduledTo = Math.max(session.scheduledTo, now);

            for (let guard = 0; guard < 8 && session.scheduledTo < horizon; guard++) {
                const from = session.scheduledTo;
                const segment = this.segmentAt(from + 1e-7);
                const segmentEnd = segment.ctx0 + (segment.b - segment.a);
                const to = Math.min(horizon, segmentEnd);
                const mediaFrom = segment.a + (from - segment.ctx0);
                const mediaTo = mediaFrom + (to - from);

                this.clickBeats(mediaFrom, mediaTo, (media, accent) => {
                    const when = segment.ctx0 + (media - segment.a);

                    if (when >= now) {
                        this.sound(when, accent);
                        session.beats.push({ when, accent });
                    }
                });

                if (to <= from) {
                    if (!session.loop)
                        break;

                    session.scheduledTo = segmentEnd + 1e-7;
                } else {
                    session.scheduledTo = to;
                }
            }
        }

        clickBeats(from, to, each) {
            const { grid } = this;
            const first = Math.ceil(grid.beatAt(from) / grid.unit - 1e-9);

            for (let k = first; ; k++) {
                const beat = k * grid.unit;
                const media = grid.secondsAt(beat);

                if (media >= to - 1e-9)
                    break;

                if (media >= from - 1e-9)
                    each(media, Math.abs(beat / grid.perBar - Math.round(beat / grid.perBar)) < 1e-6);
            }
        }

        sound(when, accent) {
            if (!this.clickBus) {
                this.clickBus = this.ctx.createGain();
                this.clickBus.gain.value = this.settings.clickLevel;
                this.clickBus.connect(this.master);
            }

            const node = SOUNDS[this.settings.sound](this.ctx, this.clickBus, when, accent, 1);

            this.session?.clicks.add(node);
            node.onended = () => this.session?.clicks.delete(node);
        }

        preview() {
            this.ensureContext();
            this.ctx.resume();

            const now = this.ctx.currentTime + 0.03;

            this.previewNodes?.forEach((node) => {
                try {
                    node.stop();
                } catch {
                    // Already over.
                }
            });
            this.previewNodes = [
                SOUNDS[this.settings.sound](this.ctx, this.master, now, true, this.settings.clickLevel),
                SOUNDS[this.settings.sound](this.ctx, this.master, now + 0.32, false, this.settings.clickLevel),
            ];
        }

        // The music keeps playing: only the clicks already queued are dropped, and the queue is filled again
        // from now, with the voice and the grid as they are.
        requeueClicks() {
            if (!this.session)
                return;

            this.stopClicks();
            this.session.scheduledTo = this.ctx.currentTime;
            this.scheduleClicks();
        }

        setClick(on) {
            this.clickOn = on && Boolean(this.grid);

            if (this.clickOn)
                this.requeueClicks();
            else
                this.stopClicks();

            this.syncPlayer();
        }
    };
