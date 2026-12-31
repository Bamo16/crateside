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

// The handle keeps hold of the element: by the time the tip is disposed it has left the page, and a reference passed
// back from the server would arrive as null.
export function watch(element) {
    if (!element) return null;

    if (watched.size === 0) document.addEventListener("keydown", dismiss);

    watched.add(element);
    element.addEventListener("mouseleave", restore);
    element.addEventListener("focusout", restore);

    return {
        dispose() {
            watched.delete(element);
            element.removeEventListener("mouseleave", restore);
            element.removeEventListener("focusout", restore);

            if (watched.size === 0) document.removeEventListener("keydown", dismiss);
        },
    };
}
