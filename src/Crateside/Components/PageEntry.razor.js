// Brings an opened form or a result line clear of the pinned player, scrolling only if needed, then focuses it.
export function reveal(element) {
    if (!element) return;

    element.scrollIntoView({ block: "nearest" });
    const target = element.querySelector("input:checked") ?? element.querySelector("input") ?? element;
    target.focus({ preventScroll: true });
}

// Goes to the address's anchor once content that came after the page is there for it.
export function showAnchor() {
    const id = decodeURIComponent(location.hash.slice(1));

    if (id) document.getElementById(id)?.scrollIntoView({ block: "start" });
}
