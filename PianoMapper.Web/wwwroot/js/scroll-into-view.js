// Brings an element back on screen after the page above or below it changed height, moving no further than needed.
export function scrollIntoView(element) {
    element.scrollIntoView({ block: "nearest" });
}
