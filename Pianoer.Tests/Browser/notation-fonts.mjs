import assert from "node:assert/strict";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const playwright = require(process.env.PLAYWRIGHT_MODULE ?? "playwright");
const engine = process.env.PIANOMAPPER_BROWSER ?? "chromium";
const url = process.env.PIANOMAPPER_URL;
assert.ok(url, "Set PIANOMAPPER_URL to a running Pianoer.");
const browser = await playwright[engine].launch();

try {
    for (const [width, height] of [[390, 844], [820, 1180]]) {
        const page = await browser.newPage({ viewport: { width, height }, isMobile: true, hasTouch: true });
        try {
            await page.goto(url);
            await page.locator(".score-canvas-layer canvas").first().waitFor({ timeout: 60000 });
            const result = await page.evaluate(async () => {
                const canvasModule = await import("/js/canvas.js");
                const fonts = [...document.fonts].map(face => ({
                    family: face.family.replaceAll('"', ""), style: face.style, weight: face.weight, status: face.status,
                }));
                const samples = [
                    { family: "PianoER Notation", style: "normal 400", text: "Très léger — śpiewnie" },
                    { family: "PianoER Notation", style: "normal 700", text: "D.S. al Coda" },
                    { family: "PianoER Notation", style: "italic 400", text: "più mosso" },
                    { family: "PianoER Notation", style: "italic 700", text: "8va" },
                    { family: "PianoER Music", style: "normal 400", text: "𝅝𝅗𝅥𝅘𝅥𝅘𝅥𝅮𝅘𝅥𝅯𝅘𝅥𝅰♭♯♮𝄪𝄫" },
                    { family: "PianoER Symbols", style: "normal 400", text: "△○" },
                ];
                const textCanvas = document.createElement("canvas");
                textCanvas.width = 700;
                textCanvas.height = 140;
                const context = textCanvas.getContext("2d");
                const pixelsOf = (sample, fallback) => {
                    context.clearRect(0, 0, textCanvas.width, textCanvas.height);
                    context.font = `${sample.style} 40px '${sample.family}', ${fallback}`;
                    context.fillText(sample.text, 10, 85);
                    return context.getImageData(0, 0, textCanvas.width, textCanvas.height).data;
                };
                const samplesDrawn = samples.map(sample => {
                    const serif = pixelsOf(sample, "serif");
                    const monospace = pixelsOf(sample, "monospace");
                    return {
                        text: sample.text,
                        hasInk: serif.some((channel, index) => index % 4 === 3 && channel !== 0),
                        sameWithBothFallbacks: serif.every((channel, index) => channel === monospace[index]),
                    };
                });

                // Draw a real score layer, including the decomposed musical note sequences that MusicXML uses in tempo marks.
                const canvas = document.createElement("canvas");
                Object.assign(canvas.style, { position: "fixed", left: "-2000px", top: "0", width: "928px", height: "304px" });
                document.body.append(canvas);
                const calls = [];
                const fillText = CanvasRenderingContext2D.prototype.fillText;
                CanvasRenderingContext2D.prototype.fillText = function (text, ...args) {
                    calls.push({ text, font: this.font });
                    return fillText.call(this, text, ...args);
                };
                try {
                    canvasModule.initializeScoreCanvas(canvas);
                    const lines = [0.46, 0.38, 0.30, 0.22, 0.14, -0.2, -0.28, -0.36, -0.44, -0.52]
                        .map(y => ({ x0: -0.95, y0: y, x1: 0.96, y1: y, kind: canvasModule.staffLineKind }));
                    const directions = [
                        { text: "𝅘𝅥𝅮 = 96", x: -0.7, y: 0.75, kind: canvasModule.directionKinds.text },
                        { text: "très léger", x: -0.1, y: 0.75, kind: canvasModule.directionKinds.expression },
                        { text: "F𝄪△7", x: 0.4, y: 0.75, kind: canvasModule.directionKinds.text },
                    ];
                    canvasModule.render(canvas, { kind: canvasModule.grandStaffSceneKind, lines, directions, glyphs: [], notes: [], beams: [], ties: [] }, false, false, null, true);
                } finally {
                    CanvasRenderingContext2D.prototype.fillText = fillText;
                    canvasModule.dispose(canvas);
                    canvas.remove();
                }
                return { fonts, samplesDrawn, calls };
            });

            for (const [family, count] of [["PianoER Notation", 4], ["PianoER Music", 1], ["PianoER Symbols", 1]]) {
                assert.deepEqual(result.fonts.filter(face => face.family === family).map(face => face.status), Array(count).fill("loaded"),
                    `${family} is loaded before the score is drawn.`);
            }
            for (const sample of result.samplesDrawn) {
                assert.ok(sample.hasInk && sample.sameWithBothFallbacks, `The bundled font draws ${sample.text} independently of the fallback.`);
            }
            for (const text of ["𝅘𝅥𝅮 = 96", "très léger", "F𝄪△7"]) {
                const drawn = result.calls.find(call => call.text === text);
                assert.ok(drawn, `The grand staff draws ${text}.`);
                assert.match(drawn.font, /PianoER Notation.*PianoER Music.*PianoER Symbols/);
            }
            console.log(`${engine} ${width}px: all notation faces loaded, glyphs drawn, and score directions use the bundled fonts.`);
        } finally {
            await page.close();
        }
    }
} finally {
    await browser.close();
}
