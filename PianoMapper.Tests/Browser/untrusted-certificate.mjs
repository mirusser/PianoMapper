import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { createRequire } from "node:module";
import { createServer as createHttpServer } from "node:http";
import { createServer as createHttpsServer } from "node:https";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const script = name => readFile(new URL(`../../PianoMapper.Web/wwwroot/js/${name}`, import.meta.url));
const files = {
    "/": ["text/html", `<!doctype html><title>Offline setup</title>
<p id="offline-status" hidden></p><button id="offline-retry" hidden>Retry offline setup</button>
<script>window.startPianoMapper = () => {};</script><script type="module" src="/js/offline-status.js"></script>`],
};
for (const name of ["offline-status.js", "local-library.js", "audio-preferences.js"]) {
    files[`/js/${name}`] = ["text/javascript", await script(name)];
}
let worker = null;
const answer = (request, response) => {
    const [type, body] = (request.url === "/service-worker.js" ? worker : files[request.url]) ?? [];
    response.writeHead(type ? 200 : 404, { "Cache-Control": "no-store", "Content-Type": type ?? "text/plain" }).end(body);
};
const listen = server => new Promise(resolve => server.listen(0, "127.0.0.1", () => resolve(server.address().port)));

const temporary = await mkdtemp(join(tmpdir(), "pianomapper-certificate-"));
const [key, certificate] = ["key.pem", "certificate.pem"].map(name => join(temporary, name));
execFileSync("openssl", ["req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-subj", "/CN=localhost",
    "-keyout", key, "-out", certificate], { stdio: "ignore" });
const https = createHttpsServer({ key: await readFile(key), cert: await readFile(certificate) }, answer);
const http = createHttpServer(answer);
const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_EXECUTABLE });
try {
    // As on a phone that opens the development server through its certificate warning.
    const context = await browser.newContext({ ignoreHTTPSErrors: true });
    const page = await context.newPage();
    const status = page.locator("#offline-status");
    const retry = page.getByRole("button", { name: "Retry offline setup" });
    worker = ["text/javascript", ""];
    await page.goto(`https://127.0.0.1:${await listen(https)}/`);
    await status.waitFor();
    assert.match(await status.textContent(), /certificate/);
    assert.doesNotMatch(await status.textContent(), /failed|ServiceWorker|https:/i, "The message is not the browser's error.");
    assert.equal(await retry.isVisible(), false, "No retry can work behind a certificate warning.");

    const httpUrl = `http://127.0.0.1:${await listen(http)}/`;
    for (const [failure, answered] of [["A bad HTTP response code (404)", null], ["unsupported MIME type", ["text/plain", ""]]]) {
        worker = answered;
        await page.goto(httpUrl);
        await status.waitFor();
        assert.match(await status.textContent(), /^Offline download failed: /);
        assert.ok((await status.textContent()).includes(failure), "Any other failure keeps the browser's error.");
        assert.equal(await retry.isVisible(), true, "Any other failure can be retried.");
    }

    worker = ["text/javascript", ""];
    await retry.click();
    await status.waitFor({ state: "hidden" });
    assert.equal(await retry.isVisible(), false);

    console.log("An untrusted certificate is explained without a retry; other failures keep their error and the retry.");
} finally {
    await browser.close();
    https.close();
    http.close();
    await rm(temporary, { recursive: true });
}
