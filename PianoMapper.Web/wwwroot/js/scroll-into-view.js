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

    const reducesMotion = matchMedia("(prefers-reduced-motion: reduce)").matches;
    scrollTo({ top: 0, behavior: reducesMotion ? "instant" : "smooth" });
}
