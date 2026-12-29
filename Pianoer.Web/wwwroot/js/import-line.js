// Gives an import's place in the server's line back when the page closes or reloads. A proxy may not tell the server that
// the browser closed the connection, and until the server notices, this browser could not import anything else.
let leaveAddress = null;

/** @param {string | null} address Where to give the running import's place back, or null when there is none. */
export function leaveOnPageHide(address) {
    leaveAddress = address;
}

export function install(target) {
    target.addEventListener("pagehide", () => {
        if (leaveAddress === null) {
            return;
        }

        target.fetch(new URL(leaveAddress, target.document.baseURI), {
            method: "POST",
            keepalive: true,
            mode: "same-origin",
            referrerPolicy: "strict-origin",
        }).catch(() => { });
        leaveAddress = null;
    });
}

if (typeof window !== "undefined") {
    install(window);
}
