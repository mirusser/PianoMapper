// Which of the 88 keys are in view while the piano is wider than its card, as on a phone. Swiping plays the keys, so the
// two arrows are how a finger gets to the others. Nothing here runs when a key is played.
const whiteKeysPerOctave = 7;
const views = new WeakMap();

// Each of controls has the two arrows and the text that names the keys in view. The card shows one of them at a time.
export function attach(container, controls, isPlayed) {
    const scroller = container.parentElement;
    const view = {
        container,
        scroller,
        isPlayed,
        whiteKeys: [...container.querySelectorAll(".piano-key-white")],
        range: null,
        chosenMiddle: null, // Where the learner moved the piano to, as a share of its width.
        left: 0,
        isWaiting: false,
    };
    const describe = () => describeKeysInView(view, controls);
    for (const { arrows: { children: [lower, higher] } } of controls) {
        lower.addEventListener("click", () => moveKeys(view, -1));
        higher.addEventListener("click", () => moveKeys(view, 1));
    }

    scroller.addEventListener("scroll", describe);
    scroller.addEventListener("scrollend", () => {
        if (Math.abs(scroller.scrollLeft - view.left) >= 1) {
            choosePlace(view, scroller.scrollLeft);
        }
    });
    container.addEventListener("lostpointercapture", () => {
        if (view.isWaiting) {
            place(view);
        }
    });
    // Also called once at the start, when the closed card is opened, and when the phone is turned or the keys get another width.
    const observer = new ResizeObserver(() => {
        if (scroller.clientWidth > 0) {
            for (const { arrows } of controls) {
                arrows.hidden = container.offsetWidth <= scroller.clientWidth;
            }

            place(view);
            describe();
        }
    });
    observer.observe(scroller);
    observer.observe(container);
    views.set(container, view);
    return () => observer.disconnect();
}

// Puts the middle of a range in the middle of the card. Called once per exercise or score, with its whole range, so that
// the piano never gives the next note away.
export function showKeys(container, lowestMidi, highestMidi, isFreePlay) {
    const view = views.get(container);
    view.range = [lowestMidi, highestMidi];
    if (!isFreePlay) {
        view.chosenMiddle = null;
    }

    place(view);
}

function place(view, behavior = "instant") {
    // The keys must not move under a finger, so this waits until it is lifted.
    view.isWaiting = view.isPlayed();
    if (view.isWaiting || !view.range) {
        return;
    }

    const { container, scroller } = view;
    view.left = limit(scroller, (view.chosenMiddle ?? middleOf(view)) * container.offsetWidth - scroller.clientWidth / 2);
    scroller.scrollTo({ left: view.left, behavior });
}

function middleOf({ container, range }) {
    const [lowest, highest] = range.map(midi => container.querySelector(`[data-midi="${midi}"]`));
    return (container.clientLeft + (lowest.offsetLeft + highest.offsetLeft + highest.offsetWidth) / 2) / container.offsetWidth;
}

// By an octave, or by the keys in view when a card shows fewer wide keys than that: no key may be skipped, because a finger
// has no other way to it.
function moveKeys(view, direction) {
    const { container, scroller, whiteKeys } = view;
    const keyWidth = container.offsetWidth / whiteKeys.length;
    const keysInView = Math.max(1, Math.floor(scroller.clientWidth / keyWidth));
    choosePlace(view, limit(scroller, view.left + direction * Math.min(whiteKeysPerOctave, keysInView) * keyWidth));
    place(view, matchMedia("(prefers-reduced-motion: reduce)").matches ? "instant" : "smooth");
}

function choosePlace(view, left) {
    view.left = left;
    view.chosenMiddle = (left + view.scroller.clientWidth / 2) / view.container.offsetWidth;
}

function limit(scroller, left) {
    // Whole pixels, which the browser does not round once more.
    return Math.min(Math.max(Math.round(left), 0), Math.max(0, scroller.scrollWidth - scroller.clientWidth));
}

function describeKeysInView({ container, scroller, whiteKeys }, controls) {
    const keyWidth = container.offsetWidth / whiteKeys.length;
    // A key counts when at least half of it is in view.
    const first = Math.max(0, Math.round(scroller.scrollLeft / keyWidth));
    const end = Math.min(whiteKeys.length, Math.round((scroller.scrollLeft + scroller.clientWidth) / keyWidth));
    const text = `${whiteKeys[first].dataset.pitch}–${whiteKeys[end - 1].dataset.pitch}`;
    for (const { arrows: { children: [lower, higher] }, label } of controls) {
        if (label.textContent !== text) {
            label.textContent = text;
        }

        // Not disabled: the button would lose the focus, and that stops a timed run.
        lower.setAttribute("aria-disabled", String(scroller.scrollLeft < 1));
        higher.setAttribute("aria-disabled", String(scroller.scrollLeft > scroller.scrollWidth - scroller.clientWidth - 1));
    }
}
