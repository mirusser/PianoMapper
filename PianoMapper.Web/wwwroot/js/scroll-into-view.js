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

// Shows the learner where to read and play once a run starts: the staff, together with the piano's keys if the window
// holds both. The page stays where it is while the staff is in view. The keyboard focus stays too, because a timed run
// stops when it is lost.
export function scrollToStaff(staffPanel) {
    const windowHeight = document.documentElement.clientHeight;
    const panel = staffPanel.getBoundingClientRect();
    const rows = staffPanel.querySelector(".piano-canvas-stack").getBoundingClientRect();
    const firstRow = staffPanel.querySelector(".score-canvas-layer").getBoundingClientRect();
    const lastBottom = rows.bottom - firstRow.top <= windowHeight ? rows.bottom : firstRow.bottom;
    if (firstRow.top >= 0 && lastBottom <= windowHeight) {
        return;
    }

    // From the most that is useful to the least.
    const parts = [[panel.top, panel.bottom], [panel.top, firstRow.bottom], [rows.top, firstRow.bottom]];
    const keys = staffPanel.parentElement.querySelector(".full-piano-keyboard");
    if (keys?.checkVisibility()) {
        const { bottom } = keys.getBoundingClientRect();
        parts.unshift([panel.top, bottom], [firstRow.top, bottom]);
    }

    const fits = ([top, bottom]) => bottom - top <= windowHeight;
    const [top, bottom] = parts.find(fits) ?? parts.at(-1);
    const margin = Math.max(0, Math.min(staffMargin, (windowHeight - (bottom - top)) / 2));
    scrollPage(scrollY + top - margin);
}

function scrollPage(top) {
    const reducesMotion = matchMedia("(prefers-reduced-motion: reduce)").matches;
    scrollTo({ top, behavior: reducesMotion ? "instant" : "smooth" });
}
