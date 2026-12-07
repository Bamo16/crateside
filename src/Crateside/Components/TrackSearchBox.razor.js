const Key = "crateside.recent";
const Kept = 8;

// The track keys of the last song pages opened in this browser, newest first.
export function recent() {
    try {
        const kept = JSON.parse(localStorage.getItem(Key) ?? "[]");

        return Array.isArray(kept) ? kept.filter(item => typeof item === "string").slice(0, Kept) : [];
    } catch {
        return [];
    }
}

export function blurElement(element) {
    element?.blur();
}

export function openTab(href) {
    window.open(href, "_blank", "noopener");
}

export function remember(trackKey) {
    const kept = recent().filter(item => item !== trackKey);

    kept.unshift(trackKey);
    localStorage.setItem(Key, JSON.stringify(kept.slice(0, Kept)));
}
