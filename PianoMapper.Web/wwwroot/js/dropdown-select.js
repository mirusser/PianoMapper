// The page side of DropdownSelect.razor, which handles the keys itself: here they are kept from also scrolling the
// page, the popover list is shown and hidden, and a press outside an open list closes it.
const handledKeys = new Set(["ArrowDown", "ArrowUp", "Home", "End", "Enter", " "]);
const attachedControls = new WeakMap();

export function attach(control, listbox, dotNetReference) {
    const keyDown = event => {
        if (event.ctrlKey || event.altKey || event.metaKey) {
            return;
        }

        const isOpen = control.getAttribute("aria-expanded") === "true";
        // A one-character key is typed text, which searches the list.
        if (handledKeys.has(event.key) || event.key.length === 1 || (isOpen && event.key === "Escape")) {
            event.preventDefault();
        }
    };
    const pointerDown = event => {
        if (!control.contains(event.target) && !listbox.contains(event.target)) {
            dotNetReference.invokeMethodAsync("CloseFromOutside")
                .catch(error => console.error("PianoMapper dropdown could not close.", error));
        }
    };

    control.addEventListener("keydown", keyDown);
    attachedControls.set(control, { listbox, keyDown, pointerDown });
}

export function show(control, isOpen) {
    const attached = attachedControls.get(control);
    if (!attached) {
        return;
    }

    const { listbox, pointerDown } = attached;
    if (!isOpen) {
        if (listbox.matches(":popover-open")) {
            listbox.hidePopover();
        }

        document.removeEventListener("pointerdown", pointerDown, true);
        return;
    }

    if (!listbox.matches(":popover-open")) {
        listbox.showPopover();
    }

    document.addEventListener("pointerdown", pointerDown, true);
    scrollActiveOptionIntoView(control, listbox);
}

export function detach(control) {
    const attached = attachedControls.get(control);
    if (!attached) {
        return;
    }

    control.removeEventListener("keydown", attached.keyDown);
    document.removeEventListener("pointerdown", attached.pointerDown, true);
    attachedControls.delete(control);
}

// Scrolls only the list: Element.scrollIntoView would scroll the page as well.
function scrollActiveOptionIntoView(control, listbox) {
    const activeId = control.getAttribute("aria-activedescendant");
    const option = activeId ? document.getElementById(activeId) : null;
    if (!option) {
        return;
    }

    const bottom = option.offsetTop + option.offsetHeight;
    if (option.offsetTop < listbox.scrollTop) {
        listbox.scrollTop = option.offsetTop;
    } else if (bottom > listbox.scrollTop + listbox.clientHeight) {
        listbox.scrollTop = bottom - listbox.clientHeight;
    }
}
