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
    const startup = document.getElementById("app-startup");
    if (startup) {
        startup.classList.add("startup-failed");
        startup.querySelector(".startup-status").textContent =
            "PianoER could not start. Check the network connection, then reload this page.";
    }
}, 15000);
