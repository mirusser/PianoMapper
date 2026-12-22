// A file dropped anywhere on the page but an enabled file input would make the browser open it in place of the app,
// and whatever was in progress (a practice run, an unsaved score) would be lost. The Saved scores drop zone invites
// dropping, so a near miss is easy: refuse file drags everywhere else. Dragged text keeps the browser's behaviour.
export function refuseStrayFileDrop(event) {
    if (!Array.from(event.dataTransfer?.types ?? []).includes("Files") || isEnabledFileInput(event.target)) {
        return;
    }

    event.preventDefault();
    event.dataTransfer.dropEffect = "none";
}

function isEnabledFileInput(target) {
    return target?.tagName === "INPUT" && target.type === "file" && !target.disabled;
}

export function install(target) {
    target.addEventListener("dragover", refuseStrayFileDrop);
    target.addEventListener("drop", refuseStrayFileDrop);
}

if (typeof window !== "undefined") {
    install(window);
}
