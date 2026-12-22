let pianoMapperStarted = false;
window.startPianoMapper = () => {
    if (!pianoMapperStarted) {
        pianoMapperStarted = true;
        return Blazor.start();
    }
};
// A missing optional status module must not block the rest of the application.
window.setTimeout(window.startPianoMapper, 500);
window.setTimeout(() => {
    const app = document.getElementById("app");
    if (app?.textContent.includes("Loading PianoMapper")) {
        app.textContent = "PianoMapper could not start. Check the network connection, then reload this page.";
    }
}, 15000);
