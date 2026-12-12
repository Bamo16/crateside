// The decoded files the page keeps while the song's page is open (#267, ADR 0124).

// About 600 MB, which holds six or seven four-minute stereo files at 44.1 kHz.
export const CACHE_LIMIT_BYTES = 600 * 1024 * 1024;

const bytesOf = (buffer) => buffer.length * buffer.numberOfChannels * 4;

export class DecodedCache {
    entries = new Map();
    ticks = 0;

    constructor(limit = CACHE_LIMIT_BYTES) {
        this.limit = limit;
    }

    get bytes() {
        let total = 0;

        for (const entry of this.entries.values())
            total += bytesOf(entry.buffer) + (entry.aligned ? bytesOf(entry.aligned.buffer) : 0);

        return total;
    }

    get ids() {
        return [...this.entries.keys()];
    }

    get(id) {
        return id === null || id === undefined ? undefined : this.entries.get(id);
    }

    // `entry` carries the decoded `buffer`, its `stamp` (what the file looked like when it was read) and `musicDb`.
    put(id, entry) {
        const kept = { aligned: null, ...entry, played: ++this.ticks };

        this.entries.set(id, kept);

        return kept;
    }

    touch(id) {
        const entry = this.entries.get(id);

        if (entry)
            entry.played = ++this.ticks;
    }

    drop(id) {
        this.entries.delete(id);
    }

    clear() {
        this.entries.clear();
    }

    // Drops the least recently played until the limit holds, never one of `keep`; returns what it dropped.
    evict(keep = []) {
        const dropped = [];

        while (this.bytes > this.limit) {
            let victim = null;

            for (const [id, entry] of this.entries)
                if (!keep.includes(id) && (victim === null || entry.played < victim.entry.played))
                    victim = { id, entry };

            if (victim === null)
                break;

            this.entries.delete(victim.id);
            dropped.push(victim.id);
        }

        return dropped;
    }
}
