self.importScripts("./service-worker-assets.js");

const cacheNamePrefix = "pianomapper-offline-";
const cacheName = cacheNamePrefix + self.assetsManifest.version;
const assets = self.assetsManifest.assets
    .filter(asset => !/service-worker(?:-assets)?\.js$|\.map$/.test(asset.url))
    .map(asset => ({ ...asset, url: new URL(asset.url, self.registration.scope).href }));
const urls = new Set(assets.map(asset => asset.url));
const isSound = asset => new URL(asset.url).pathname.endsWith(".mp3");
const appTotal = assets.filter(asset => !isSound(asset)).length;
const soundTotal = assets.length - appTotal;

function progress(app, sounds, state, error) {
    return { type: "offline-progress", version: self.assetsManifest.version, app, appTotal, sounds, soundTotal, state, error };
}

async function notify(message) {
    for (const client of await self.clients.matchAll({ includeUncontrolled: true })) {
        client.postMessage(message);
    }
}

async function inspectCache() {
    const cache = await caches.open(cacheName);
    const cached = new Set((await cache.keys()).map(request => request.url));
    const app = assets.filter(asset => !isSound(asset) && cached.has(asset.url)).length;
    const sounds = assets.filter(asset => isSound(asset) && cached.has(asset.url)).length;
    return progress(app, sounds, app === appTotal && sounds === soundTotal ? "complete" : "incomplete");
}

self.addEventListener("install", event => event.waitUntil(cachePublishedAssets()));
self.addEventListener("activate", event => event.waitUntil(activate()));
self.addEventListener("message", event => {
    if (event.data?.type === "offline-status") {
        event.waitUntil(inspectCache()
            .catch(error => progress(0, 0, "failed", error.message))
            .then(status => event.ports[0]?.postMessage(status)));
    } else if (event.data?.type === "repair-offline") {
        event.waitUntil(cachePublishedAssets());
    }
});
self.addEventListener("fetch", event => {
    const request = event.request;
    const url = new URL(request.url);
    const scope = new URL(self.registration.scope);
    if (request.method !== "GET" || url.origin !== scope.origin || url.pathname.startsWith(scope.pathname + "api/")) {
        return;
    }
    const navigation = request.mode === "navigate" &&
        (url.pathname === scope.pathname || url.pathname === scope.pathname + "index.html");
    if (navigation || urls.has(request.url)) {
        event.respondWith(loadFromCache(request, navigation));
    }
});

async function cachePublishedAssets() {
    let app = 0;
    let sounds = 0;
    try {
        const cache = await caches.open(cacheName);
        for (const asset of [...assets.filter(asset => !isSound(asset)), ...assets.filter(isSound)]) {
            const request = new Request(asset.url, { cache: "no-cache", integrity: asset.hash });
            try {
                const response = await fetch(request);
                if (!response.ok) {
                    throw new Error("HTTP " + response.status);
                }
                await cache.put(request, response);
            } catch (error) {
                throw new Error("Could not cache " + new URL(asset.url).pathname + ": " + error.message);
            }
            if (isSound(asset)) {
                sounds++;
            } else {
                app++;
            }
            await notify(progress(app, sounds, "installing"));
        }
        await notify(progress(app, sounds, "staged"));
    } catch (error) {
        await notify(progress(app, sounds, "failed", error.message));
        // A failed staged version cannot affect the active worker's cache.
        throw error;
    }
}

async function activate() {
    await Promise.all((await caches.keys())
        .filter(key => key.startsWith(cacheNamePrefix) && key !== cacheName)
        .map(key => caches.delete(key)));
    await self.clients.claim();
    await notify(await inspectCache());
}

async function loadFromCache(request, navigation) {
    const cache = await caches.open(cacheName);
    const key = navigation ? new URL("index.html", self.registration.scope).href : request;
    return await cache.match(key) ?? fetch(request);
}
