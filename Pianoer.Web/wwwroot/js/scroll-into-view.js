const staffMargin = 8;

// Brings an element back on screen after the page above or below it changed height, moving no further than needed.
export function scrollIntoView(element) {
    element.scrollIntoView({ block: "nearest" });
}

// The keyboard focus goes to the top as well: left on the button, it would be a whole page away from what is on screen.
// A click leaves the focus where it is, so that a timed run goes on.
export function scrollToTop(button) {
    if (document.activeElement === button) {
        document.querySelector(".page-header button").focus({ preventScroll: true });
    }

    scrollPage(0);
}

// Shows the learner where to read and play once a run starts or a saved score opens: the staff, together with the piano's
// keys if the window holds both, and the title above the staff if there is room left. While the staff is in view the page
// stays where it is, except that a touch screen moves down to keys that are cut off, no further than needed, if they fit
// together with the staff. The keyboard focus stays too, because a timed run stops when it is lost.
export function scrollToStaff(staffPanel) {
    const windowHeight = document.documentElement.clientHeight;
    const panel = staffPanel.getBoundingClientRect();
    const rows = staffPanel.querySelector(".piano-canvas-stack").getBoundingClientRect();
    const firstRow = staffPanel.querySelector(".score-canvas-layer").getBoundingClientRect();
    const title = document.querySelector(".piece-heading").getBoundingClientRect();
    const getVisiblePart = selector => {
        const part = staffPanel.parentElement.querySelector(selector);
        return part?.checkVisibility() ? part.getBoundingClientRect() : null;
    };
    const keys = getVisiblePart(".full-piano-keyboard");
    // On a phone the arrows, which bring the other keys, are a row under them.
    const pianoBottom = getVisiblePart(".full-piano-keyboard-scroll + .piano-key-navigation")?.bottom ?? keys?.bottom;
    const fits = ([top, bottom]) => bottom - top <= windowHeight;
    const getMargin = ([top, bottom]) => Math.max(0, Math.min(staffMargin, (windowHeight - (bottom - top)) / 2));
    // Not to the pixel, because the browser rounds the place an earlier start scrolled to.
    const isInView = ([top, bottom]) => top > -1 && bottom < windowHeight + 1;
    const rowsAndKeys = keys && [[firstRow.top, pianoBottom], [firstRow.top, keys.bottom]].find(fits);
    const lastBottom = fits([firstRow.top, rows.bottom]) ? rows.bottom : firstRow.bottom;
    if (isInView([firstRow.top, lastBottom])) {
        if (rowsAndKeys && !isInView(rowsAndKeys) && matchMedia("(pointer: coarse)").matches) {
            scrollPage(scrollY + rowsAndKeys[1] + getMargin(rowsAndKeys) - windowHeight);
        }

        return;
    }

    // From the most that is useful to the least.
    const parts = [
        [title.top, panel.bottom], [panel.top, panel.bottom], [panel.top, firstRow.bottom], [rows.top, firstRow.bottom],
    ];
    if (rowsAndKeys) {
        parts.unshift([title.top, pianoBottom], [panel.top, pianoBottom], [panel.top, keys.bottom], rowsAndKeys);
    }

    const part = parts.find(fits) ?? parts.at(-1);
    scrollPage(scrollY + part[0] - getMargin(part));
}

function scrollPage(top) {
    const reducesMotion = matchMedia("(prefers-reduced-motion: reduce)").matches;
    scrollTo({ top, behavior: reducesMotion ? "instant" : "smooth" });
}
