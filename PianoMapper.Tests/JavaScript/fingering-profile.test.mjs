import assert from "node:assert/strict";
import test from "node:test";

import { readFingeringProfileJson, writeFingeringProfileJson } from "../../PianoMapper.Web/wwwroot/js/fingering-profile.js";

test("readFingeringProfileJson reports unavailable when IndexedDB is absent", async () => {
    assert.deepEqual(await readFingeringProfileJson(), { json: null, isAvailable: false });
});

test("writeFingeringProfileJson cannot confirm a write when IndexedDB is absent", async () => {
    assert.deepEqual(await writeFingeringProfileJson('{"rightMaximum":8}'), { isAvailable: false });
});
