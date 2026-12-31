let handler = null;

function typing(target) {
    return target instanceof HTMLElement && (target.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName));
}

// `/` focuses the box from anywhere except a text field; Ctrl+K from everywhere. Below the breakpoint the box is a button.
export function bind(root) {
    if (!root) return;

    unbind();
    handler = event => {
        const slash = event.key === "/" && !event.ctrlKey && !event.metaKey && !event.altKey && !typing(event.target);
        const ctrlK = (event.ctrlKey || event.metaKey) && !event.altKey && event.key.toLowerCase() === "k";

        if (!slash && !ctrlK)
            return;

        event.preventDefault();

        const button = root.querySelector(".open-button");

        if (button && getComputedStyle(button).display !== "none")
            button.click();
        else
            root.querySelector("input")?.focus();
    };
    document.addEventListener("keydown", handler);
}

export function unbind() {
    if (handler)
        document.removeEventListener("keydown", handler);

    handler = null;
}

export function focusInput(root) {
    if (!root) return;

    root.querySelector("input")?.focus();
}
