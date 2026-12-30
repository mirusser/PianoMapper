// Canvas text has no reliable fallback for music notation on every device. Ship the faces used for score directions,
// numerals and chord symbols, including the combining musical note characters in MusicXML tempo marks.
export const notationFontFamily = "'PianoER Notation', 'PianoER Music', 'PianoER Symbols', 'Noto Serif', Georgia, 'DejaVu Serif', 'Noto Music', serif";

const notationFaces = [
    ["PianoER Notation", "notation-regular.woff2", "normal", "400"],
    ["PianoER Notation", "notation-bold.woff2", "normal", "700"],
    ["PianoER Notation", "notation-italic.woff2", "italic", "400"],
    ["PianoER Notation", "notation-bold-italic.woff2", "italic", "700"],
    ["PianoER Music", "notation-music.woff2", "normal", "100 900"],
    ["PianoER Symbols", "notation-symbols.woff2", "normal", "100 900"],
];

// canvas.js is imported before the page's first render. Wait for the fonts before it measures or prepares a score layer,
// since a canvas painted with a fallback font will otherwise keep that drawing when the proper font arrives.
if (globalThis.document?.fonts && typeof globalThis.FontFace === "function") {
    await Promise.allSettled(notationFaces.map(async ([family, filename, style, weight]) => {
        const url = new URL(`../fonts/${filename}`, import.meta.url);
        const face = new FontFace(family, `url("${url.href}") format("woff2")`, { style, weight });
        document.fonts.add(face);
        await face.load();
    }));
}
