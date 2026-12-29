import { readPreference, writePreference } from "./local-library.js";

export async function readFingeringProfileJson() {
    try {
        return { json: await readPreference("fingering"), isAvailable: true };
    } catch {
        return { json: null, isAvailable: false };
    }
}

export async function writeFingeringProfileJson(json) {
    try {
        await writePreference("fingering", json);
        return { isAvailable: true };
    } catch {
        return { isAvailable: false };
    }
}
