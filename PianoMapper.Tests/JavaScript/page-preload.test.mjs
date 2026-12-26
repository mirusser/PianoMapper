import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const webRoot = new URL("../../PianoMapper.Web/wwwroot/", import.meta.url);

test("The page loads the staff's script and every script it imports along with itself", async () => {
    const page = await readFile(new URL("index.html", webRoot), "utf8");
    const preloaded = [...page.matchAll(/<link rel="modulepreload" href="([^"]+)" \/>/g)].map(match => match[1]);
    const needed = new Set(["js/canvas.js"]);
    for (const script of needed) {
        const source = await readFile(new URL(script, webRoot), "utf8");
        for (const [, imported] of source.matchAll(/^(?:import .*|\}) from "\.\/([^"]+)";$/gm)) {
            needed.add(`js/${imported}`);
        }
    }

    assert.ok(needed.size > 6, `Only ${[...needed]} found.`);
    assert.deepEqual([...needed].filter(script => !preloaded.includes(script)), []);
});
