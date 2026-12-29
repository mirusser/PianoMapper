// Lets the learner drag the grip under the saved-score list, or press the arrow keys on it, to change how tall the
// list may grow, and remembers that height in this browser. It listens on the document because the list and its grip
// come and go with searches; the height is a CSS variable on the page's root, so a new list has it from the start.
const storageKey = "pianomapper-saved-score-list-height-v1";
const heightProperty = "--saved-score-list-height";
const gripSelector = ".saved-score-resizer";
const minimumHeight = 96;
const maximumViewportShare = 0.8; // The same cap as .saved-score-list has in app.css.
const keyboardStep = 40;

// A height that already shows every score must not lower the limit, or a short page of scores would shrink a long one.
export function limitHeight(requested, contentHeight, currentLimit, viewportHeight) {
    const maximum = Math.max(minimumHeight, viewportHeight * maximumViewportShare);
    const height = Math.round(Math.min(maximum, Math.max(minimumHeight, requested)));
    return height >= contentHeight ? Math.max(height, Math.round(currentLimit)) : height;
}

export function readHeight(storage) {
    try {
        const height = Number(storage().getItem(storageKey));
        return Number.isFinite(height) && height >= minimumHeight ? height : null;
    } catch {
        return null;
    }
}

function saveHeight(storage, height) {
    try {
        storage().setItem(storageKey, String(height));
    } catch {
        // Storage is disabled or full: the height holds for this visit only.
    }
}

// storage is a function, because reading window.localStorage itself throws where storage is blocked.
export function install(page, view, storage) {
    const root = page.documentElement;
    let drag = null;
    let height = readHeight(storage);
    if (height !== null) {
        root.style.setProperty(heightProperty, `${height}px`);
    }

    const describe = grip => {
        grip.setAttribute("aria-valuemin", String(minimumHeight));
        grip.setAttribute("aria-valuemax", String(Math.round(view.innerHeight * maximumViewportShare)));
        grip.setAttribute("aria-valuenow", String(Math.round(grip.previousElementSibling.offsetHeight)));
    };
    const resize = (grip, requested) => {
        const list = grip.previousElementSibling;
        const contentHeight = list.scrollHeight + list.offsetHeight - list.clientHeight;
        const currentLimit = parseFloat(view.getComputedStyle(list).maxHeight);
        height = limitHeight(requested, contentHeight, currentLimit, view.innerHeight);
        root.style.setProperty(heightProperty, `${height}px`);
        describe(grip);
    };
    const endDrag = event => {
        if (drag?.pointerId !== event.pointerId) {
            return;
        }

        if (drag.moved) {
            saveHeight(storage, height);
        }

        drag = null;
    };

    page.addEventListener("focusin", event => {
        const grip = event.target.closest?.(gripSelector);
        if (grip) {
            describe(grip);
        }
    });
    page.addEventListener("pointerdown", event => {
        const grip = event.target.closest?.(gripSelector);
        if (!grip || event.button !== 0 || drag) {
            return;
        }

        grip.setPointerCapture(event.pointerId);
        drag = {
            grip,
            pointerId: event.pointerId,
            startY: event.clientY,
            startHeight: grip.previousElementSibling.offsetHeight,
            moved: false,
        };
    });
    page.addEventListener("pointermove", event => {
        if (drag?.pointerId === event.pointerId && drag.grip.isConnected) {
            drag.moved = true;
            resize(drag.grip, drag.startHeight + event.clientY - drag.startY);
        }
    });
    page.addEventListener("pointerup", endDrag);
    page.addEventListener("pointercancel", endDrag);
    page.addEventListener("keydown", event => {
        const grip = event.target.closest?.(gripSelector);
        const direction = { ArrowDown: 1, ArrowUp: -1 }[event.key];
        if (!grip || !direction || event.ctrlKey || event.altKey || event.metaKey) {
            return;
        }

        event.preventDefault();
        resize(grip, grip.previousElementSibling.offsetHeight + direction * keyboardStep);
        saveHeight(storage, height);
    });
}

if (typeof window !== "undefined") {
    install(document, window, () => window.localStorage);
}
