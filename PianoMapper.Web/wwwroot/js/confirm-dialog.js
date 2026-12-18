// The page side of ConfirmDialog.razor: a modal <dialog>, so focus stays inside it and Escape cancels it. Its buttons
// close it through their form (method "dialog"), which leaves the chosen one's value as its return value. When it
// closes, focus goes back to what had it before.
export function open(dialog, dotNetReference) {
    if (dialog.open) {
        return;
    }

    const returnFocus = document.activeElement;
    const closed = () => {
        dialog.removeEventListener("close", closed);
        if (returnFocus?.isConnected && typeof returnFocus.focus === "function") {
            returnFocus.focus();
        }

        dotNetReference.invokeMethodAsync("HandleClosed", dialog.returnValue === "confirm")
            .catch(error => console.error("PianoMapper confirmation could not report its answer.", error));
    };
    dialog.returnValue = "";
    dialog.addEventListener("close", closed);
    dialog.showModal();
}

export function close(dialog) {
    if (dialog.open) {
        dialog.close();
    }
}
