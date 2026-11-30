import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const stylesheetUrl = new URL("../../PianoMapper.Web/wwwroot/css/app.css", import.meta.url);

test("page layout does not cap the available browser width", async () => {
    const stylesheet = await readFile(stylesheetUrl, "utf8");
    const mainRule = stylesheet.match(/main\s*{(?<declarations>[^}]*)}/)?.groups?.declarations;

    assert.ok(mainRule);
    assert.match(mainRule, /max-width:\s*none;/);
});

test("focused white piano keys stay behind black keys", async () => {
    const stylesheet = await readFile(stylesheetUrl, "utf8");
    const declarations = selector => stylesheet.match(new RegExp(`${selector.replaceAll(".", "\\.")}\\s*{([^}]*)}`))?.[1];
    const focus = declarations(".piano-key:focus-visible");
    const white = declarations(".piano-key-white");
    const black = declarations(".piano-key-black");
    const activeWhite = declarations(".piano-key-white.piano-key-active");
    const stack = rule => Number(rule?.match(/z-index:\s*(\d+)/)?.[1]);

    assert.ok(focus && white && black && activeWhite);
    assert.ok((stack(focus) || stack(activeWhite) || stack(white)) < stack(black));
});
