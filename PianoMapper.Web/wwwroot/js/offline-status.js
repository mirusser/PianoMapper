import { storageStatus, readPreference } from "./local-library.js";

let registration;
let database;
let active;
let downloading;
let failure;
let isCertificateUntrusted = false;
let lastCheck = 0;

// Chromium opens a site through its certificate warning but refuses every worker of that site, so a retry cannot help. It
// tells this from other security errors only in the message. Firefox registers the worker.
const isCertificateRefusal = error => error.name === "SecurityError" && error.message.includes("SSL certificate error");

function render() {
    // Offline setup starts before Blazor renders the Device storage panel.
    const output = document.getElementById("offline-status");
    const retry = document.getElementById("offline-retry");
    if (!output || !retry) {
        return;
    }

    const ready = database?.isAvailable && active?.state === "complete" && navigator.serviceWorker?.controller;
    const state = downloading ?? active;
    const error = failure ?? active?.error;
    const messages = [];
    if (ready) {
        messages.push("Ready");
    }
    if (state && state.state !== "complete") {
        messages.push(`App ${state.app}/${state.appTotal} · Sounds ${state.sounds}/${state.soundTotal}`);
    }
    if (registration?.waiting) {
        messages.push("Update ready after closing all tabs");
    }
    if (isCertificateUntrusted) {
        messages.push("This page cannot open offline, because the browser does not trust its certificate. " +
            "While it stays open, you can keep practicing without a connection.");
    }
    if (error) {
        messages.push("Offline download failed: " + error);
    }
    output.toggleAttribute("data-ready", Boolean(ready));
    const status = messages.join(" · ");
    if (output.textContent !== status) {
        output.textContent = status;
        output.hidden = !status;
    }
    retry.hidden = !error && active?.state !== "incomplete";
    retry.onclick = retrySetup;
}

async function inspect() {
    if (Date.now() - lastCheck > 5000) {
        lastCheck = Date.now();
        database = await storageStatus();
    }
    if (registration?.active) {
        const channel = new MessageChannel();
        const timeout = setTimeout(() => channel.port1.close(), 2000);
        channel.port1.onmessage = event => {
            clearTimeout(timeout);
            channel.port1.close();
            active = event.data;
            if (active.version === downloading?.version) {
                downloading = undefined;
            }
            render();
        };
        registration.active.postMessage({ type: "offline-status" }, [channel.port2]);
    }
    render();
}

async function start() {
    failure = undefined;
    isCertificateUntrusted = false;
    try {
        if (navigator.serviceWorker) {
            registration = await navigator.serviceWorker.register("service-worker.js", { updateViaCache: "none" });
            if (registration.active) {
                await registration.update();
            }
        } else {
            failure = "Service workers are unavailable in this browser.";
        }
    } catch (error) {
        if (!navigator.serviceWorker?.controller) {
            isCertificateUntrusted = isCertificateRefusal(error);
            failure = isCertificateUntrusted ? undefined : error.message;
        }
    }
    await inspect();
}

function retrySetup() {
    lastCheck = 0;
    if (active?.state === "incomplete") {
        registration?.active?.postMessage({ type: "repair-offline" });
    }
    void start();
}

navigator.serviceWorker?.addEventListener("message", event => {
    const message = event.data;
    if (message?.type !== "offline-progress") {
        return;
    }
    if (message.state === "failed") {
        failure = message.error;
        downloading = undefined;
    } else {
        downloading = message;
        failure = undefined;
    }
    render();
});
navigator.serviceWorker?.addEventListener("controllerchange", inspect);
void start();
setInterval(inspect, 3000);

// Audio initialization may be deferred until a user gesture, even past the first backup.
void readPreference("sound").catch(() => {});

// Refresh previously committed panel choices and options before the first Blazor render. A slow or blocked database must
// not prevent the application from starting with their synchronous mirrors.
await Promise.race([
    Promise.all(["panels", "options"].map(key => readPreference(key).catch(() => {}))),
    new Promise(resolve => setTimeout(resolve, 200)),
]);
void window.startPianoMapper();
