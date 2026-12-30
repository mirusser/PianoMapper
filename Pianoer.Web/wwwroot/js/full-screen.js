// The page side of FullScreenButton.razor: fills the screen with the grand staff's panel. The whole page goes full screen and
// app.css lays the panel over it (.staff-full-screen), because messages, dialogs and tooltips stand outside the panel and
// would not show if the panel alone took the screen. In a browser without full screen for pages (Safari on an iPhone), or one
// that refuses it, the same layout fills the window.
import { fitRows } from "./canvas.js";

const fullScreenClass = "staff-full-screen";

let isOn = false;
let attached;

export function attach(button, dotNetReference) {
    detach();

    const panel = button.closest(".grand-staff-panel");
    const getPanelTop = () => panel.getBoundingClientRect().top;
    let panelTop = 0;

    const show = shouldFill => {
        if (shouldFill === isOn) {
            return;
        }

        isOn = shouldFill;
        if (isOn && !panel.contains(document.activeElement)) {
            // Or the focus would be lost with the panel that has it, which stops a run (keyboard.js).
            panel.closest(".play-surface").focus({ preventScroll: true });
        }

        document.documentElement.classList.toggle(fullScreenClass, isOn);
        fitRows();
        if (!isOn) {
            // The staff goes back to its place in the window, also when a phone was turned meanwhile.
            scrollBy({ top: getPanelTop() - panelTop, behavior: "instant" });
        }

        dotNetReference.invokeMethodAsync("HandleChanged", isOn)
            .catch(error => console.error("Pianoer full screen button could not change.", error));
    };
    // The event comes when the page has its new size, so the staff is laid out and drawn only once.
    const screenChanged = () => show(document.fullscreenElement === document.documentElement);
    const enter = async () => {
        panelTop = getPanelTop();
        try {
            await document.documentElement.requestFullscreen({ navigationUI: "hide" });
        } catch {
            show(true);
        }
    };
    const leave = async () => {
        if (document.fullscreenElement) {
            await document.exitFullscreen();
        } else {
            show(false);
        }
    };
    // Listens here and not in C#, because a browser lets a page take the screen only straight after a press.
    const click = () => isOn ? leave() : enter();
    // The browser itself ends its own full screen with Escape.
    const keyDown = event => {
        if (event.key === "Escape" && isOn && !document.fullscreenElement && !event.defaultPrevented &&
            !event.target.closest?.("dialog[open]")) {
            show(false);
        }
    };

    button.addEventListener("click", click);
    document.addEventListener("fullscreenchange", screenChanged);
    document.addEventListener("keydown", keyDown);
    attached = { button, click, screenChanged, keyDown };
}

export function detach() {
    if (!attached) {
        return;
    }

    const { button, click, screenChanged, keyDown } = attached;
    button.removeEventListener("click", click);
    document.removeEventListener("fullscreenchange", screenChanged);
    document.removeEventListener("keydown", keyDown);
    attached = undefined;
    isOn = false;
    document.documentElement.classList.toggle(fullScreenClass, false);
}
