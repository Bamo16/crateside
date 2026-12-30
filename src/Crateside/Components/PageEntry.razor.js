// Brings an opened form or a result line clear of the pinned player, scrolling only if needed, then focuses it.
export function reveal(element) {
    element.scrollIntoView({ block: "nearest" });
    const target = element.querySelector("input:checked") ?? element.querySelector("input") ?? element;
    target.focus({ preventScroll: true });
}
