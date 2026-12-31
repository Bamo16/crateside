export function openPicker(box) {
    if (!box) return;

    const fold = box.querySelector("details");

    if (fold) fold.open = true;

    box.querySelector("input[type=radio]:checked")?.focus({ preventScroll: true });
    box.scrollIntoView({ block: "start" });
}
