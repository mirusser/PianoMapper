let pianoerStarted = false;
window.startPianoer = () => {
    if (!pianoerStarted) {
        pianoerStarted = true;
        return Blazor.start();
    }
};
// The font of the panels' titles is ready when the page first shows them, and still there once it is offline. Without it they
// are in the font of the other text.
document.fonts.load('1rem "PianoER Title"').catch(() => { });
// So is the font of the title above the staff, for the moment a score or an exercise comes on it.
document.fonts.load('italic 1rem "PianoER Piece"').catch(() => { });
// Fetch the score's fonts while Blazor starts; the canvas module waits for them before its first draw.
import("./staff-fonts.js").catch(() => { });
// A missing optional status module must not block the rest of the application.
window.setTimeout(window.startPianoer, 500);
window.setTimeout(() => {
    const startup = document.getElementById("app-startup");
    if (startup) {
        startup.classList.add("startup-failed");
        startup.querySelector(".startup-status").textContent =
            "PianoER could not start. Check the network connection, then reload this page.";
    }
}, 15000);
