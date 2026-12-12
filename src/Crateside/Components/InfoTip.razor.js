const watched = new Set();

function dismiss(event) {
    if (event.key !== "Escape") return;

    for (const element of watched) {
        if (element.matches(":hover, :focus-within")) element.classList.add("dismissed");
    }
}

function restore(event) {
    event.currentTarget.classList.remove("dismissed");
}

export function watch(element) {
    if (watched.size === 0) document.addEventListener("keydown", dismiss);

    watched.add(element);
    element.addEventListener("mouseleave", restore);
    element.addEventListener("focusout", restore);
}

export function unwatch(element) {
    watched.delete(element);
    element.removeEventListener("mouseleave", restore);
    element.removeEventListener("focusout", restore);

    if (watched.size === 0) document.removeEventListener("keydown", dismiss);
}
