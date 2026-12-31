// The sticky index marks the section or panel in view, and scrolls to one without leaving the page.
// Targets are looked up on every scroll, since folding a section removes its panels.
export function watch(index) {
    if (!index) return null;

    const links = () => [...index.querySelectorAll("a[data-panel]")];

    const mark = () => {
        const all = links();
        const targets = all.map((link) => document.getElementById(link.dataset.panel));
        const current = targets.findLast((target) => target && target.getBoundingClientRect().top <= 120)
            ?? targets.find((target) => target);

        all.forEach((link, i) => link.classList.toggle("in-view", targets[i] === current));
    };

    const go = (event) => {
        const link = event.target.closest("a[data-panel]");
        const target = link && document.getElementById(link.dataset.panel);

        if (!target)
            return;

        event.preventDefault();
        target.scrollIntoView({ behavior: "smooth", block: "start" });
        history.replaceState(null, "", `#${target.id}`);
    };

    let pending = false;
    const onScroll = () => {
        if (pending)
            return;

        pending = true;
        requestAnimationFrame(() => {
            pending = false;
            mark();
        });
    };

    index.addEventListener("click", go);
    window.addEventListener("scroll", onScroll, { passive: true });
    mark();

    return {
        dispose() {
            index.removeEventListener("click", go);
            window.removeEventListener("scroll", onScroll);
        },
    };
}

// A row of panels that wraps does so in even rows (3 + 3, not 5 + 1): as many columns as fit at the panel's
// minimum width, then the fewest rows those make, then the fewest columns that still make those rows.
export function balanceColumns(fit, count) {
    const rows = Math.ceil(count / Math.min(Math.max(fit, 1), Math.max(count, 1)));

    return Math.max(1, Math.ceil(count / Math.max(rows, 1)));
}

export function balanceOf(index) {
    if (!index) return null;

    return balance(index.closest(".grid") ?? document.body);
}

export function balance(root) {
    const gap = 12;

    const apply = () => {
        for (const box of root.querySelectorAll("[data-balance]")) {
            const min = Number(box.dataset.balance) || 300;
            const fit = Math.floor((box.clientWidth + gap) / (min + gap));
            const cols = balanceColumns(fit, box.children.length);

            box.style.setProperty("--cols", String(cols));
            box.dataset.cols = String(cols);
        }
    };

    let pending = false;
    const soon = () => {
        if (pending)
            return;

        pending = true;
        requestAnimationFrame(() => {
            pending = false;
            apply();
        });
    };

    // Folding a section adds and removes panels; a resize changes how many fit.
    const resize = new ResizeObserver(soon);
    const mutate = new MutationObserver(soon);

    resize.observe(root);
    mutate.observe(root, { childList: true, subtree: true });
    apply();

    return {
        dispose() {
            resize.disconnect();
            mutate.disconnect();
        },
    };
}

// A cookie rather than local storage, so the server renders the page already folded.
export function remember(name, ids) {
    document.cookie = `${name}=${ids}; path=/; max-age=31536000; samesite=lax`;
}
