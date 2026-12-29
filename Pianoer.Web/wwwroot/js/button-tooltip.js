// Shows the name in an icon button's data-tooltip while the mouse rests on it, while it has the keyboard focus, or
// after a long press on a touch screen. One element on the body holds the name, because the lists these buttons are in
// scroll and would cut it off. It is hidden from screen readers: the button's own label already says more.
const buttonSelector = "[data-tooltip]";
const showDelay = 250;
const longPressDelay = 450;
const longPressLinger = 1500; // The finger covers the button, so the name stays a moment after it lifts.
const gap = 8;
const margin = 4;

export function placeTooltip(button, tooltip, viewportWidth) {
    const centred = button.left + (button.width - tooltip.width) / 2;
    const above = button.top - gap - tooltip.height;
    return {
        left: Math.max(margin, Math.min(centred, viewportWidth - margin - tooltip.width)),
        top: above >= margin ? above : button.bottom + gap,
    };
}

export function install(page, view) {
    const tooltip = page.createElement("div");
    tooltip.className = "button-tooltip";
    tooltip.hidden = true;
    tooltip.setAttribute("aria-hidden", "true");
    page.body.append(tooltip);

    let current = null; // The button that is named, or about to be.
    let longPressed = null; // The button whose next click only ends a long press.
    let timer;

    const findButton = event => event.target.closest?.(buttonSelector) ?? null;
    const hide = () => {
        view.clearTimeout(timer);
        current = null;
        tooltip.hidden = true;
    };
    const show = button => {
        if (!button.isConnected) {
            return;
        }

        tooltip.textContent = button.dataset.tooltip;
        tooltip.hidden = false;
        const size = { width: tooltip.offsetWidth, height: tooltip.offsetHeight };
        const { left, top } = placeTooltip(button.getBoundingClientRect(), size, page.documentElement.clientWidth);
        tooltip.style.left = `${left}px`;
        tooltip.style.top = `${top}px`;
    };
    const showAfter = (button, delay, shown) => {
        hide();
        current = button;
        timer = view.setTimeout(() => {
            show(button);
            shown?.();
        }, delay);
    };

    page.addEventListener("pointerover", event => {
        const button = findButton(event);
        if (event.pointerType === "touch" || button === current) {
            return;
        }

        if (button) {
            showAfter(button, showDelay);
        } else {
            hide();
        }
    });
    page.addEventListener("pointerdown", event => {
        longPressed = null;
        hide();
        const button = findButton(event);
        if (button && event.pointerType === "touch") {
            showAfter(button, longPressDelay, () => { longPressed = button; });
        }
    });
    page.addEventListener("pointerup", event => {
        if (event.pointerType !== "touch") {
            return;
        }

        if (longPressed) {
            timer = view.setTimeout(hide, longPressLinger);
        } else {
            hide();
        }
    });
    page.addEventListener("pointercancel", hide);
    // A long press must not open the browser's own menu over the name.
    page.addEventListener("contextmenu", event => {
        if (event.pointerType === "touch" && findButton(event)) {
            event.preventDefault();
        }
    });
    // Capturing, so the click that ends a long press never reaches the button.
    page.addEventListener("click", event => {
        const button = findButton(event);
        if (button && button === longPressed) {
            longPressed = null;
            event.preventDefault();
            event.stopPropagation();
            return;
        }

        hide();
    }, true);
    page.addEventListener("focusin", event => {
        const button = findButton(event);
        if (button?.matches(":focus-visible")) {
            showAfter(button, showDelay);
        }
    });
    page.addEventListener("focusout", event => {
        if (findButton(event)) {
            hide();
        }
    });
    page.addEventListener("keydown", event => {
        longPressed = null;
        if (event.key === "Escape") {
            hide();
        }
    });
    // A name still to come stays due: focusing a button can scroll it into view first.
    page.addEventListener("scroll", () => {
        if (!tooltip.hidden) {
            hide();
        }
    }, true);
}

if (typeof window !== "undefined") {
    install(document, window);
}
