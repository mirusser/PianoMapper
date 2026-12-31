import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

import { pianoPitchClassColors } from "../../Pianoer.Web/wwwroot/js/pitch-class-colors.js";

const stylesheetUrl = new URL("../../Pianoer.Web/wwwroot/css/app.css", import.meta.url);
const canvasScriptUrl = new URL("../../Pianoer.Web/wwwroot/js/canvas.js", import.meta.url);
const narrowWindow = "@media (max-width: 48rem)";
const phone = "@media (max-width: 32rem)";
const touchOrNarrow = "@media (max-width: 32rem), (max-width: 60rem) and (pointer: coarse)";

// Every rule of the stylesheet as { media, selectors, body }; media is undefined outside a media query.
const readRules = async () => {
    const stylesheet = (await readFile(stylesheetUrl, "utf8")).replaceAll(/\/\*[\s\S]*?\*\//g, "");
    const rules = [];
    const open = [];

    for (const [, prelude, body] of stylesheet.matchAll(/([^{}]*)\{|([^{}]*)\}/g)) {
        if (prelude !== undefined) {
            open.push(prelude.trim());
        } else {
            const selectors = open.pop().split(/,\s*(?![^()]*\))/);
            rules.push({ media: open.find(outer => outer.startsWith("@media")), selectors, body });
        }
    }

    return rules;
};

// The declarations of every rule that lists the selector, joined in source order.
const declarationsOf = (rules, selector, media) => rules
    .filter(rule => rule.media === media && rule.selectors.includes(selector))
    .map(rule => rule.body)
    .join("");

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

test("page, cards and options share their insets", async () => {
    const rules = await readRules();
    const padding = selector => declarationsOf(rules, selector).match(/(?<![\w-])padding:\s*([^;]*);/)?.[1];

    assert.match(padding("main"), /var\(--page-inset\)/);
    for (const card of [".control-card", ".score-card", ".visualization-panel"]) {
        assert.match(padding(card) ?? "", /var\(--card-inset\)/, card);
    }
    for (const options of [".view-options", ".color-key"]) {
        assert.match(padding(options) ?? "", /var\(--box-inset\)/, options);
    }

    const menu = declarationsOf(rules, ".panel-menu");
    assert.match(menu, /left:\s*var\(--page-inset\);/);
    assert.match(menu, /width:[^;]*var\(--page-inset\)/);
});

test("the panel menu's groups are told apart by space, without lines between them", async () => {
    const rules = (await readRules()).filter(({ selectors }) => selectors.some(selector => selector.includes(".panel-menu-group")));

    assert.ok(rules.length > 0);
    assert.ok(rules.every(({ body }) => !body.includes("border")));
});

// Browser/panel-visibility.mjs measures the distances on the page.
test("panels stand close together, and only an open card leaves more room under it", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".visualization-stack"), /(?<![\w-])gap:\s*0\.1rem;/);
    assert.match(declarationsOf(rules, ".analysis-grid"), /(?<![\w-])gap:\s*0\.1rem 0\.65rem;/);
    assert.match(declarationsOf(rules, ".settings-card[open]"), /margin-bottom:\s*0\.7rem;/);
    for (const panel of [".visualization-panel", ".control-card", ".score-card", ".settings-card", ".timing-metronome-card"]) {
        assert.doesNotMatch(declarationsOf(rules, panel), /margin(-top|-bottom)?:(?!\s*0;)/, panel);
    }
});

// Browser/panel-outline.mjs measures the outline and the strings on the page.
test("the groups in a panel have no frame, line or fill of their own, in any window", async () => {
    const rules = await readRules();
    const insets = declarationsOf(rules, ":root", narrowWindow);

    assert.match(insets, /--page-inset:\s*0\.25rem;/);
    assert.match(insets, /--card-inset:\s*0\.5rem;/);

    const groups = [
        ".section-box",
        ".timing-section",
        ".learning-disclosure",
        ".exercise-progress",
        ".metronome-controls",
        ".saved-score-list",
        ".saved-score-bar",
        ".score-file-picker",
        ".fingering-editor",
        ".storage-row",
        ".restore-preview",
        ".loaded-score-settings",
        ".loaded-score-bottom",
        ".loaded-score-results",
    ];
    for (const group of groups) {
        const own = rules.filter(({ selectors }) => selectors.some(selector => selector.split(/\s*[ >+~]\s*/).at(-1) === group));
        assert.ok(own.length > 0, group);
        for (const { media, body } of own) {
            assert.doesNotMatch(body, /(?<![\w-])(?:border(?:-(?:top|bottom|left|right))?|background|box-shadow):(?!\s*(?:0|none);)/, `${group} ${media ?? ""}`);
        }
    }
});

// A file, because the site's content security policy allows no font in the stylesheet itself (deploy/aws/site.yaml).
// Browser/panel-outline.mjs checks their letters in a browser, and the page without them.
test("the fonts of the panels' titles and of the title above the staff are loaded as the page starts and come with their license", async () => {
    const stylesheet = await readFile(stylesheetUrl, "utf8");
    const rules = await readRules();
    const start = await readFile(new URL("../js/start.js", stylesheetUrl), "utf8");
    const faces = [...stylesheet.matchAll(/@font-face \{\s*font-family: "([^"]+)";\s*src: url\("([^"]+)"\)([^}]*)/g)];
    const titles = [[".control-card-heading h2", ""], [".piece-heading > h2", "italic "]];

    assert.equal(faces.length, titles.length);
    for (const [index, [, family, source, descriptors]] of faces.entries()) {
        const [title, style] = titles[index];
        const file = new URL(source, stylesheetUrl);
        assert.match(declarationsOf(rules, title), new RegExp(`font-family:\\s*"${family}", Inter,`), title);
        assert.ok(start.includes(`document.fonts.load('${style}1rem "${family}"')`), family);
        // A browser would slant an italic font once more if its face did not say what it is.
        for (const italic of [declarationsOf(rules, title), descriptors]) {
            assert.equal(/font-style:\s*italic;/.test(italic), style !== "", title);
        }
        assert.equal((await readFile(file)).toString("latin1", 0, 4), "wOF2");
        assert.match(await readFile(new URL(file.href.replace(/\.woff2$/, ".LICENSE.txt")), "utf8"), /SIL OPEN FONT LICENSE Version 1\.1/);
        // The license asks for another name for a changed copy.
        assert.doesNotMatch(family, /Lexend|Figtree/);
    }
});

// The grand staff is right under the header, so a message in the page's flow would move it during a run.
test("in a narrow window the message fills its row, whatever its length, with its close button at the right end, and moves nothing", async () => {
    const rules = await readRules();
    const message = declarationsOf(rules, ".status-chip", narrowWindow);

    assert.match(declarationsOf(rules, ".status-chip"), /position:\s*absolute;/);
    assert.doesNotMatch(message, /position:/);
    assert.match(message, /left:\s*0;/);
    assert.match(message, /right:\s*0;/);
    assert.match(message, /top:\s*3\.35rem;/);
    assert.doesNotMatch(message, /(?<![\w-])width:/);
    assert.match(message, /max-width:\s*none;/);
    assert.match(message, /justify-content:\s*space-between;/);
});

test("the play surface's focus outline fits the page inset", async () => {
    const focus = declarationsOf(await readRules(), ".play-surface:focus-visible");

    assert.match(focus, /outline-offset:[^;]*var\(--page-inset\) - 3px/);
});

test("the active dropdown option uses the pink selection accent", async () => {
    const option = declarationsOf(await readRules(), ".dropdown-select-option-active");

    assert.match(option, /outline:\s*2px solid #ff7bd5;/);
    assert.match(option, /outline-offset:\s*-2px;/);
});

// LevelPictureTests proves that nothing touches or runs off the paper on a staff of 118.8 px or more.
test("a guided path picture gets no narrower than its notes allow", async () => {
    const stylesheet = await readFile(stylesheetUrl, "utf8");
    const narrowestColumn = Number(stylesheet.match(/minmax\(max\((\d+)px, \(100% - 7 \* 0\.6rem\) \/ 8\), 1fr\)/)?.[1]);
    const [, widestShrunk, narrowPicture] = stylesheet.match(/@container \(max-width: (\d+)px\) \{\s*\.level-picture > div \{([^}]*)\}/);
    const scale = Number(narrowPicture.match(/transform: scale\(([\d.]+)\);/)?.[1]);
    const margins = 2 * Number(stylesheet.match(/\.level-picture > div \{\s*position: relative;\s*margin-inline: (\d+)px;/)?.[1]);

    assert.ok(narrowestColumn / scale - margins >= 118.8, "a shrunk picture");
    assert.ok(Number(widestShrunk) - margins >= 118.8, "a full-size picture");
    assert.match(narrowPicture, new RegExp(`width: calc\\(${Math.round(100 / scale)}% - ${margins}px\\);`));
});

// LevelPictureTests proves the same for every setup of Practice, with a staff of 136 px and 5 px more paper above and below.
test("a picture in Practice has the paper its notes need", async () => {
    const rules = await readRules();
    const margins = 2 * Number(declarationsOf(rules, ".level-picture > div").match(/margin-inline:\s*(\d+)px;/)?.[1]);
    const narrowestInList = Number(declarationsOf(rules, ".dropdown-select-pictures .dropdown-select-option")
        .match(/grid-template-columns:.*minmax\((\d+)px, 1fr\);/)?.[1]);

    assert.ok(narrowestInList - margins >= 136, `${narrowestInList} px in the list`);
    for (const picture of [".section-box > .level-picture", ".dropdown-select-pictures .level-picture"]) {
        assert.match(declarationsOf(rules, picture), /padding-block:\s*5px;/, picture);
    }
});

test("the picture above Start is as wide as its box, like the button", async () => {
    const picture = declarationsOf(await readRules(), ".section-box > .level-picture");

    assert.doesNotMatch(picture, /(?<![\w-])(?:max-)?width:/);
    assert.doesNotMatch(picture, /justify-self:|margin-inline:/);
});

test("long file names and term columns do not widen a narrow page", async () => {
    const rules = await readRules();

    for (const status of [".status-chip", ".score-library-column > p"]) {
        assert.match(declarationsOf(rules, status), /overflow-wrap:\s*anywhere;/, status);
    }
    assert.match(declarationsOf(rules, ".music-term-grid"), /minmax\(min\(100%,/);
});

test("a stacked control group is as tall as its controls", async () => {
    const group = declarationsOf(await readRules(), ".control-group", "@media (max-width: 32rem)");

    assert.match(group, /flex-basis:\s*auto;/);
});

test("on a phone the staff header's run button and its row of staff buttons take the full width", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".grand-staff-header", phone), /display:\s*grid;/);
    for (const row of [".grand-staff-header .run-bar-actions", ".grand-staff-header > .controls > .controls"]) {
        assert.match(declarationsOf(rules, row, phone), /grid-column:\s*1 \/ -1;/, row);
    }
});

test("the grand staff's title is there for screen readers only and takes no room", async () => {
    const title = declarationsOf(await readRules(), ".grand-staff-header h2");

    assert.match(title, /position:\s*absolute;/);
    assert.match(title, /clip-path:\s*inset\(50%\);/);
    assert.doesNotMatch(title, /display:\s*none|visibility:\s*hidden/, "Those hide it from screen readers too.");
});

// A grade comes and goes during a run; the staff under the header must not move with it.
test("the staff header's first line has one height, with or without a grade", async () => {
    const rules = await readRules();

    for (const media of [undefined, phone]) {
        const rows = declarationsOf(rules, ".grand-staff-header", media).match(/grid-template-rows:\s*([\d.]+)rem(?: auto)?;/);
        assert.ok(Number(rows?.[1]) * 16 >= 18, `the grade is 18 px tall ${media}`);
    }
    for (const cell of [".grand-staff-header .panel-context", ".run-bar-readout"]) {
        assert.match(declarationsOf(rules, cell), /grid-row:\s*1;/, cell);
    }
});

test("a full window has all of the staff header in one row, with the buttons first", async () => {
    const actions = declarationsOf(await readRules(), ".run-bar-actions", "@media (width > 77rem)");

    assert.match(actions, /grid-row:\s*1;/);
    assert.match(actions, /grid-column:\s*1;/);
});

// Browser/staff-controls.mjs measures both of these in a browser.
test("the title above the staff takes the same height with any text or none, so the staff keeps its place", async () => {
    const rules = await readRules();
    const rem = (selector, property, media) => Number(
        declarationsOf(rules, selector, media).match(new RegExp(`(?<![\\w-])${property}:\\s*([\\d.]+)rem`))?.[1]);
    const lines = declarationsOf(rules, ".piece-heading > *");

    assert.match(lines, /white-space:\s*nowrap;/);
    assert.match(lines, /text-overflow:\s*ellipsis;/);
    for (const media of [undefined, phone]) {
        const title = rem(".piece-heading > h2", "line-height", media);
        assert.ok(title + rem(".piece-heading > p", "line-height") <= rem(".piece-heading", "height", media), media);
    }
});

test("every run command takes one line, which no exercise name can break", async () => {
    const rules = await readRules();
    // Over 56rem the staff's own buttons share the row.
    const narrow = "@media (max-width: 44rem), (56rem < width <= 64rem)";
    const wide = "@media (width > 44rem)";

    assert.match(declarationsOf(rules, ".run-bar-command-short"), /display:\s*none;/);
    assert.match(declarationsOf(rules, ".run-bar-command-long", narrow), /display:\s*none;/);
    assert.match(declarationsOf(rules, ".run-bar-command-short", narrow), /display:\s*inline;/);
    assert.match(declarationsOf(rules, ".run-bar-actions", wide), /flex-wrap:\s*nowrap;/);
    assert.match(declarationsOf(rules, ".run-bar-command-long", wide), /text-overflow:\s*ellipsis;/);
});

test("the staff's own buttons keep their place whatever the run bar shows", async () => {
    const rules = await readRules();
    const narrowerHeader = "@media (32rem < width <= 56rem)";

    assert.match(declarationsOf(rules, ".grand-staff-header > .controls", "@media (width > 77rem)"), /flex:\s*none;/);
    assert.match(declarationsOf(rules, ".grand-staff-header > .controls > .controls", narrowerHeader), /grid-row:\s*3;/);
    assert.match(declarationsOf(rules, ".grand-staff-header > .controls > .controls", narrowerHeader), /justify-self:\s*end;/);
});

// Browser/staff-controls.mjs measures this row in a browser.
test("on a phone on its side the staff header's buttons share one row", async () => {
    const rules = await readRules();
    const onItsSide = "@media (40rem <= width <= 60rem) and (pointer: coarse)";
    const sharedWithUpright = "@media (22.5rem <= width <= 32rem), (40rem <= width <= 60rem) and (pointer: coarse)";

    assert.match(declarationsOf(rules, ".run-bar-actions"), /grid-row:\s*2;/);
    for (const media of [undefined, onItsSide]) {
        assert.match(declarationsOf(rules, ".grand-staff-header > .controls > .controls", media), /grid-row:\s*2;/, media);
    }
    assert.match(declarationsOf(rules, ".run-bar-command-long", onItsSide), /display:\s*none;/, "An exercise's name has no room there.");
    assert.match(declarationsOf(rules, ".run-bar-command-short", onItsSide), /display:\s*inline;/);
    assert.match(declarationsOf(rules, ".grand-staff-header .run-bar-actions", sharedWithUpright), /grid-template-columns:/);
});

test("measure navigation is compact on a computer and fills its row on a phone", async () => {
    const rules = await readRules();
    const button = ".score-page-navigation > button";

    assert.match(declarationsOf(rules, button), /width:\s*2\.55rem;/);
    assert.match(declarationsOf(rules, ".score-page-navigation", touchOrNarrow), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, button, touchOrNarrow), /width:\s*100%;/);
    assert.match(declarationsOf(rules, button, touchOrNarrow), /min-height:\s*2\.75rem;/);
});

// Browser/full-screen.mjs measures full screen in a browser.
test("in full screen the staff fills the window, and of the rest of the page only messages show", async () => {
    const rules = await readRules();
    const declarations = selector => declarationsOf(rules, `.staff-full-screen ${selector}`);
    const layer = rule => Number(rule.match(/z-index:\s*(\d+);/)[1]);

    for (const hidden of [".page-header", ".piece-heading", ".visualization-stack", ".page-footer"]) {
        assert.match(declarations(hidden), /visibility:\s*hidden;/, hidden);
    }
    for (const shown of [".grand-staff-panel", ".status-chip"]) {
        assert.match(declarations(shown), /visibility:\s*visible;/, shown);
    }
    assert.doesNotMatch(declarations(".play-surface") + declarations("main"), /visibility|display/, "A hidden play surface would lose the focus, which stops a run.");
    assert.match(declarations(".grand-staff-panel"), /position:\s*fixed;\s*inset:\s*0;/);
    assert.match(declarations(".status-chip"), /position:\s*fixed;/);
    assert.ok(layer(declarations(".status-chip")) > layer(declarations(".grand-staff-panel")));
});

// Browser/full-screen.mjs measures the marks and the button in a browser.
test("in full screen the color key leaves its marks' white rims whole, in line with the page", async () => {
    const rules = await readRules();
    const rim = declarationsOf(rules, ".legend-light .legend-mark").match(/box-shadow:\s*0 0 0 ([\d.]+px)/)[1];
    const key = declarationsOf(rules, ".staff-full-screen .grand-staff-panel > .color-key", narrowWindow);

    assert.equal(key.match(/padding-left:\s*([^;]*);/)?.[1], rim, "It scrolls, so what stands out of its padding is cut off.");
    assert.equal(key.match(/margin-left:\s*([^;]*);/)?.[1], `-${rim}`);
});

test("in full screen on a phone on its side the playback button shows one word and is still called Play score", async () => {
    const rules = await readRules();
    const rest = declarationsOf(rules, ".staff-full-screen .staff-transport-play > span > span", "@media (39rem < width <= 60rem) and (pointer: coarse)");

    assert.match(rest, /clip-path:\s*inset\(50%\);/);
    assert.doesNotMatch(rest, /display|visibility/, "A screen reader reads the whole name.");
});

test("the full screen button is as large as the arrows beside it", async () => {
    const rules = await readRules();
    const size = (selector, media) => ["width", "min-height"]
        .map(name => declarationsOf(rules, selector, media).match(new RegExp(`(?<![\\w-])${name}:\\s*([^;]*);`))?.[1]);

    assert.deepEqual(size(".full-screen-button"), size(".score-page-navigation > button"));
    assert.deepEqual(size(".full-screen-button", touchOrNarrow), ["2.75rem", "2.75rem"]);
});

test("in a narrow computer window the tiles of Staff view fill their rows", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".view-option-controls > :is(.control-checkbox, .timing-field)", narrowWindow), /flex:\s*1 1 auto;/);
    assert.match(declarationsOf(rules, ".staff-view-options > :is(.control-checkbox, .timing-field)", narrowWindow), /flex-basis:\s*30%;/);
    assert.match(declarationsOf(rules, ".staff-view-options > .staff-size-controls", narrowWindow), /flex-basis:\s*100%;/);
    assert.match(declarationsOf(rules, ".staff-size-stepper", narrowWindow), /flex:\s*1;/);
});

// Browser/full-screen.mjs taps them.
test("a finger that has left the screen leaves no button of the staff lit", async () => {
    const hovers = (await readRules()).filter(({ selectors }) => selectors.some(selector =>
        /^(button|\.button-\w+|\.staff-size-stepper > button|\.staff-header-tools > button|\.staff-transport-stepper > button|\.staff-metronome|\.full-screen-button):hover/.test(selector)));

    assert.ok(hovers.length >= 9);
    assert.ok(hovers.every(({ media, body }) => media === "@media (hover: hover)" || /background:\s*transparent;/.test(body)));
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("on a phone Staff view is a list with a full-width row for every setting", async () => {
    const rules = await readRules();
    const onPhone = selector => declarationsOf(rules, selector, touchOrNarrow);
    const field = onPhone(".staff-view-options > :is(.staff-theme-field, .staff-size-controls, .timing-field, .staff-view-tempo)");

    assert.match(onPhone(".staff-view-options"), /grid-template-columns:\s*minmax\(0, 1fr\);/);
    assert.match(onPhone(".staff-view-options > .control-checkbox"), /justify-content:\s*space-between;/);
    assert.match(onPhone(".staff-view-options > .control-checkbox"), /min-height:\s*44px;/);
    assert.match(field, /width:\s*100%;/);
    assert.match(field, /margin:\s*0;/);
});

// Browser/piano-keys.mjs measures the keys in a browser.
test("the piano's keys are as wide as ever until the learner makes them wider, and the note names still get their room", async () => {
    const rules = await readRules();
    const piano = declarationsOf(rules, ".full-piano-keyboard");

    assert.match(piano, /--least-width:\s*64rem;/);
    assert.match(piano, /(?<![\w-])width:\s*calc\(var\(--key-width\) \* max\(100%, var\(--least-width\)\)\);/);
    assert.match(declarationsOf(rules, ".full-piano-keyboard-name-labels"), /--least-width:\s*84rem;/);
    assert.match(declarationsOf(rules, ".full-piano-keyboard-octave-labels"), /--least-width:\s*112rem;/);
});

// Browser/page-header.mjs compares the picture and presses it in a browser.
test("the title in the header is a link that looks like plain text", async () => {
    const rules = await readRules();
    const link = declarationsOf(rules, ".eyebrow > a");

    assert.match(link, /(?<![\w-])color:\s*inherit;/);
    assert.match(link, /text-decoration:\s*none;/);
    assert.ok(declarationsOf(rules, "a:focus-visible"));
    assert.deepEqual(rules.filter(({ selectors }) => selectors.some(selector => /\.eyebrow.*:(hover|active)/.test(selector))), []);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("the Loaded score uses a shared passage and full-width practice tiles", async () => {
    const rules = await readRules();
    const phoneOrNarrow = "@media (max-width: 48rem), (max-width: 60rem) and (pointer: coarse)";
    const wide = "@media (min-width: 36rem)";

    assert.match(declarationsOf(rules, ".loaded-score-bottom > button", phoneOrNarrow), /flex:\s*1;/);
    assert.match(declarationsOf(rules, ".loaded-score-unload-heading", phoneOrNarrow), /display:\s*none;/);
    assert.match(declarationsOf(rules, ".loaded-score-card .loaded-score-passage-fields"), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, ".loaded-score-card .loaded-score-practice-fields", wide), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, ".loaded-score-practice-fields > .control-checkbox"), /grid-column:\s*1 \/ -1;/);
});

// Browser/staff-controls.mjs measures both places in a browser.
test("the tempo stands in the staff header, and on a phone in Staff view instead", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".staff-view-tempo"), /display:\s*none;/);
    assert.match(declarationsOf(rules, ".staff-view-tempo", touchOrNarrow), /display:\s*flex;/);
    assert.match(declarationsOf(rules, ".grand-staff-transport > .staff-transport-tempo", touchOrNarrow), /display:\s*none;/);
});

test("the staff tempo input uses the pink focus accent", async () => {
    const rules = await readRules();
    assert.match(declarationsOf(rules, ".staff-transport-tempo-value input:focus"), /outline:\s*2px solid #ff7bd5;/);
});

// Browser/staff-controls.mjs measures the field in a browser.
test("the search field's icon stands clear of the text and lets presses through to the field", async () => {
    const rules = await readRules();
    const icon = declarationsOf(rules, ".saved-score-search > .action-icon");
    const rem = (declarations, name) => Number(declarations.match(new RegExp(`(?<![\\w-])${name}:\\s*([\\d.]+)rem;`))?.[1]);
    const iconEnd = rem(icon, "left") + rem(declarationsOf(rules, ".action-icon"), "width");

    assert.match(icon, /pointer-events:\s*none;/);
    const textStart = Number(declarationsOf(rules, ".saved-score-search input").match(/(?<![\w-])padding:(?:\s*[\d.]+rem){3}\s*([\d.]+)rem;/)?.[1]);
    assert.ok(textStart >= iconEnd + 0.3, `The text starts at ${textStart}rem and the icon ends at ${iconEnd}rem.`);
});

// Browser/saved-score-list-scroll.mjs scrolls and drags them in a browser.
test("the saved-score list hands a scroll on to the page, and on a phone only the middle of its grip takes a swipe", async () => {
    const rules = await readRules();
    for (const { media } of rules.filter(rule => rule.selectors.includes(".saved-score-list"))) {
        assert.doesNotMatch(declarationsOf(rules, ".saved-score-list", media), /overscroll-behavior/,
            "The list never keeps a scroll that it cannot use itself.");
    }
    const grip = declarationsOf(rules, ".saved-score-resizer", "@media (pointer: coarse)");
    assert.match(grip, /(?<![\w-])width:\s*6rem;/);
    assert.match(grip, /margin-inline:\s*auto;/);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("on a phone Save score fills its row below pagination when upright", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".saved-score-bar > button", touchOrNarrow), /flex:\s*1;/);
    assert.match(declarationsOf(rules, ".saved-score-pagination", phone), /flex-basis:\s*100%;/);
    assert.match(declarationsOf(rules, ".saved-score-pagination", phone), /order:\s*-1;/);
    assert.match(declarationsOf(rules, ".saved-score-bar", phone), /reading-flow:\s*flex-visual;/);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("Fingering tools uses a flat editor with full-width note and finger fields on portrait phones", async () => {
    const rules = await readRules();
    const portraitPanel = "@media (max-width: 36rem)";
    assert.match(declarationsOf(rules, ".fingering-actions"), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, ".fingering-editor > :is(.fingering-note-picker, .fingering-finger-picker)", portraitPanel), /grid-column:\s*1 \/ -1;/);
    assert.match(declarationsOf(rules, ".fingering-edit-actions", "@media (max-width: 70rem)"), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.doesNotMatch(declarationsOf(rules, ".fingering-editor"), /border:|background:|padding:/);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("on a phone every row of a run's buttons is as wide as the card, with Stay here on a row of its own", async () => {
    const rules = await readRules();
    const buttons = ".exercise-progress > .controls";
    const onItsSide = "@media (32rem < width <= 60rem) and (pointer: coarse)";
    const wholeRow = /grid-column:\s*1 \/ -1;/;

    assert.match(declarationsOf(rules, buttons, touchOrNarrow), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, `${buttons}:not(:has(> .button-primary))`, onItsSide), /grid-template-columns:\s*repeat\(3, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, `${buttons} > .button-quiet + .button-quiet`, touchOrNarrow), wholeRow);
    assert.match(declarationsOf(rules, `${buttons} > :is(.button-primary, .button-quiet)`, phone), wholeRow);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("Device storage matches backup and restore actions at the right and fills portrait rows", async () => {
    const rules = await readRules();
    const portraitPanel = "@media (max-width: 36rem)";
    for (const selector of [".storage-backup-actions", ".storage-restore-actions"]) {
        const actions = declarationsOf(rules, selector);
        assert.match(actions, /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
        assert.match(actions, /width:\s*min\(100%, var\(--storage-action-width\)\);/);
        assert.match(actions, /justify-self:\s*end;/);
        assert.match(declarationsOf(rules, selector, portraitPanel), /width:\s*100%;/);
    }
    assert.match(declarationsOf(rules, ".storage-row > button", portraitPanel), /width:\s*100%;/);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("the piano's range and arrows stand in its heading, and on a phone in a row of their own under the keys", async () => {
    const rules = await readRules();
    const inHeading = ".piano-keyboard-heading > .piano-key-navigation";
    const underKeys = ".full-piano-keyboard-scroll + .piano-key-navigation";

    assert.match(declarationsOf(rules, ".card-options-toolbar"), /margin-left:\s*auto;/);
    assert.doesNotMatch(declarationsOf(rules, inHeading), /display:\s*none;/);
    assert.match(declarationsOf(rules, inHeading, touchOrNarrow), /display:\s*none;/);
    assert.match(declarationsOf(rules, underKeys), /display:\s*none;\s*justify-content:\s*space-between;/);
    assert.match(declarationsOf(rules, underKeys, touchOrNarrow), /display:\s*flex;/);
});

// Browser/staff-controls.mjs measures every heading in a browser.
test("a card's chevron comes last in its heading, right after Hide", async () => {
    const rules = await readRules();
    const order = selector => Number(declarationsOf(rules, selector).match(/(?<![\w-])order:\s*(\d+);/)?.[1]);

    assert.match(declarationsOf(rules, ".panel-hide-button"), /margin-left:\s*auto;/);
    assert.ok(order(".settings-card > summary::after") > order(".panel-hide-button"));
});

test("the tiles under a heading keep clear of it", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".practice-card .practice-feedback .controls"), /margin-top:\s*0\.55rem;/);
});

test("Start stands apart from the recommended level and the drill", async () => {
    const start = declarationsOf(await readRules(), ".note-reading-start-actions .button-primary");

    assert.match(start, /margin-bottom:\s*1\.05rem;/);
});

test("a closed sound view beside an open one is as tall as its heading", async () => {
    const closed = declarationsOf(await readRules(), ".analysis-card:not([open])");

    assert.match(closed, /align-self:\s*start;/);
});

test("the score drop zone's file input fills it and its upload icon stands beside the copy", async () => {
    const rules = await readRules();
    const input = declarationsOf(rules, ".score-drop-zone input");

    assert.match(declarationsOf(rules, ".score-drop-zone"), /position:\s*relative;/);
    assert.match(input, /position:\s*absolute;/);
    assert.match(input, /inset:\s*0;/);
    assert.match(input, /opacity:\s*0;/);
    assert.match(input, /cursor:\s*pointer;/);
    assert.match(declarationsOf(rules, ".score-drop-zone-prompt"), /display:\s*flex;/);
    assert.match(declarationsOf(rules, ".score-drop-zone-copy"), /display:\s*grid;/);
});

test("the AI choice takes the whole width of the Scores panel in every window", async () => {
    const rules = await readRules();
    const choice = ".score-file-picker .ai-import-choice";

    assert.match(declarationsOf(rules, choice), /flex:\s*1 1 100%;/);
    for (const { media, body } of rules.filter(rule => rule.media && rule.selectors.includes(choice))) {
        assert.doesNotMatch(body, /flex/, media);
    }
});

test("an import's progress stands over the drop zone's prompt, which keeps its room, so nothing moves", async () => {
    const rules = await readRules();

    for (const part of [".score-drop-zone-prompt", ".score-drop-zone-progress"]) {
        assert.match(declarationsOf(rules, part), /grid-area:\s*1 \/ 1;/, part);
    }
    assert.match(declarationsOf(rules, ".score-drop-zone:has(input:disabled) .score-drop-zone-prompt"), /visibility:\s*hidden;/);
    assert.doesNotMatch(declarationsOf(rules, ".score-drop-zone:has(input:disabled)"), /opacity/, "The progress is not faded.");
});

test("the unsaved import's message has a box of its own, and takes a row above the buttons on a phone and in a narrow window", async () => {
    const rules = await readRules();

    for (const media of [touchOrNarrow, narrowWindow]) {
        const row = declarationsOf(rules, ".unsaved-import:not(:empty)", media);
        assert.match(row, /flex-basis:\s*100%;/, media);
        assert.match(row, /order:\s*-1;/, media);
    }
    assert.match(declarationsOf(rules, ".unsaved-import:not(:empty)"), /border:\s*1px solid/);
});

test("a tap on a phone shows no browser flash: every control draws its own pressed and chosen look", async () => {
    assert.match(declarationsOf(await readRules(), ":root"), /-webkit-tap-highlight-color:\s*transparent;/);
});

// Browser/page-header.mjs measures the staff in a browser.
test("the header's staff takes no presses, and every window shows one of its two drawings", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".header-staff svg"), /pointer-events:\s*none;/);
    assert.match(declarationsOf(rules, ".header-staff svg:last-child", "@media (width > 40rem)"), /display:\s*none;/);
    assert.match(declarationsOf(rules, ".header-staff svg:first-child", "@media (width <= 40rem)"), /display:\s*none;/);
});

// Browser/page-footer.mjs measures the footer in a browser.
test("the page's end is three quarters of the window, in a unit that a phone's address bar does not change", async () => {
    const rules = await readRules();
    const footer = declarationsOf(rules, ".page-footer");

    assert.match(declarationsOf(rules, ":root"), /--page-footer-height:\s*75vh;/);
    assert.match(footer, /min-height:\s*var\(--page-footer-height\);/);
    assert.doesNotMatch(footer, /border|box-shadow/, "It is not a card.");
});

test("the page's end does not move the light at the page's top", async () => {
    const body = declarationsOf(await readRules(), "body");

    // 8% of the page's height without the footer, as the light stood before there was one.
    assert.match(body, /circle at 92% calc\(8% - 0\.08 \* var\(--page-footer-height\)\)/);
});

// The sheet's custom properties and the canvas's own paper and ink, in dark and light mode.
const readSheets = async rules => {
    const script = await readFile(canvasScriptUrl, "utf8");
    const palette = name => script.match(new RegExp(`const ${name} = \\{(.*?)\\n\\};`, "s"))[1];
    const ink = name => palette(name).match(/^ {4}note: "(#\w+)"/m)[1];
    const property = (selector, name) => declarationsOf(rules, selector).match(new RegExp(`--sheet-${name}:\\s*(#\\w+);`))?.[1];
    const sheet = selector => ({ paper: property(selector, "paper"), ink: property(selector, "ink") });

    return [
        { ...sheet(".score-sheet"), canvasPaper: script.match(/const canvasBackground = "(#\w+)"/)[1], canvasInk: ink("darkGrandStaffPalette"), verdict: "" },
        {
            ...sheet(".score-sheet-light"),
            canvasPaper: palette("lightGrandStaffPalette").match(/background: "(#\w+)"/)[1],
            canvasInk: ink("lightGrandStaffPalette"),
            verdict: ".score-sheet-light ",
        },
    ];
};
const toRgb = color => (color.length === 4 ? [...color.slice(1)].map(digit => digit + digit) : color.match(/\w\w/g))
    .map(channel => parseInt(channel, 16));
// WCAG 2.2.
const contrastRatio = (first, second) => {
    const luminance = rgb => rgb
        .map(channel => channel / 255)
        .map(channel => channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4)
        .reduce((sum, channel, index) => sum + channel * [0.2126, 0.7152, 0.0722][index], 0);
    const [lighter, darker] = [luminance(first), luminance(second)].sort((one, other) => other - one);
    return (lighter + 0.05) / (darker + 0.05);
};

// Browser/score-sheet.mjs measures the sheet in a browser.
test("the rows of the staff share one sheet that has the canvas's own paper and ink, so no seam shows", async () => {
    const rules = await readRules();
    const sheet = declarationsOf(rules, ".score-sheet");
    const canvas = declarationsOf(rules, ".piano-canvas");

    for (const { paper, ink, canvasPaper, canvasInk } of await readSheets(rules)) {
        assert.deepEqual(toRgb(paper), toRgb(canvasPaper));
        assert.equal(ink, canvasInk);
    }
    assert.doesNotMatch(sheet, /gap/);
    assert.match(sheet, /background:\s*var\(--sheet-paper\);/);
    assert.match(sheet, /border:\s*1px solid var\(--sheet-edge\);/);
    assert.match(canvas, /border:\s*0;/, "The sheet has the only edge, and the picture is not fitted inside another.");
    assert.match(canvas, /background:\s*none;/);
    // Clipping would put the playback cursor's layer behind a mask, and an inset shadow in place of the border dropped
    // frames in Firefox while a score was playing.
    assert.doesNotMatch(sheet, /overflow|clip-path|mask|box-shadow/);
});

test("the words on the sheet reach 4.5:1 on its paper in both modes", async () => {
    const rules = await readRules();
    const quietShare = Number(declarationsOf(rules, ".score-sheet")
        .match(/--sheet-quiet-ink:\s*color-mix\(in srgb, var\(--sheet-ink\) (\d+)%, var\(--sheet-paper\)\);/)[1]) / 100;

    assert.match(declarationsOf(rules, ".score-row-label"), /(?<![\w-])color:\s*var\(--sheet-quiet-ink\);/);
    assert.match(declarationsOf(rules, ".score-row-label-current"), /(?<![\w-])color:\s*var\(--sheet-ink\);/);
    for (const { paper, ink, verdict } of await readSheets(rules)) {
        const background = toRgb(paper);
        const quiet = toRgb(ink).map((channel, index) => channel * quietShare + background[index] * (1 - quietShare));
        assert.ok(contrastRatio(quiet, background) >= 4.5, `The quiet ink on ${paper}`);
        for (const name of ["correct", "early", "late"]) {
            const color = declarationsOf(rules, `${verdict}.verdict-${name}`).match(/(?<![\w-])color:\s*(#\w+);/)[1];
            assert.ok(contrastRatio(toRgb(color), background) >= 4.5, `${name}, ${color} on ${paper}`);
        }
    }
});

test("the timing gauge takes no more height than the label it stands beside, on a phone too", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".score-row-label"), /line-height:\s*1rem;/);
    for (const media of [undefined, phone]) {
        assert.doesNotMatch(declarationsOf(rules, ".timing-gauge", media), /padding|border|display:\s*grid/, media);
    }
});

// Browser/exercise-end.mjs measures it in a browser.
test("the timing gauge keeps its place in the label's row when the row's status makes way for the countdown", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".score-row-label"), /display:\s*grid;/);
    assert.match(declarationsOf(rules, ".timing-gauge"), /grid-column:\s*2;/);
    assert.match(declarationsOf(rules, ".score-row-status"), /grid-column:\s*3;/);
});

test("on a phone the whole sheet scrolls sideways in one piece", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".piano-canvas-stack-score", phone), /overflow-x:\s*auto;/);
    assert.match(declarationsOf(rules, ".piano-canvas-stack-score > .score-sheet", phone), /min-width:\s*calc\(40rem \* var\(--staff-scale\)\);/);
});

// Browser/piano-keys.mjs presses, slides and taps the keys in a browser.
test("a piano key takes no hover or press look of other buttons, and a pressed key's color wins over its own hover", async () => {
    const rules = await readRules();
    const hover = ".piano-key:hover:not(:disabled, .piano-key-active)";

    assert.ok(declarationsOf(rules, "button:hover:not(:disabled, .piano-key)", "@media (hover: hover)"));
    assert.match(declarationsOf(rules, "button:active:not(:disabled, .piano-key)"), /transform:\s*translateY\(1px\);/);
    // A finger leaves no pointer behind that could leave the key again, so on a touch screen a hover would stay.
    assert.match(declarationsOf(rules, hover, "@media (hover: hover)"), /background:\s*#463264;/);
    assert.deepEqual(rules
        .filter(({ media, selectors }) => selectors.some(selector => /\.piano-key\S*:hover/.test(selector)) && media !== "@media (hover: hover)")
        .map(rule => rule.selectors), []);
});

test("white and black keys share one pressed color, and the name on a pressed key can be read", async () => {
    const rules = await readRules();
    const [white, black] = ["white", "black"].map(kind =>
        declarationsOf(rules, `.piano-key-${kind}.piano-key-active`).match(/background:\s*([^;]*);/)[1]);
    const nameColor = declarationsOf(rules, ".piano-key-active .piano-key-label").match(/color:\s*(#\w+);/)?.[1];

    assert.equal(white, black);
    assert.match(white, /#8b5cf6/);
    assert.ok(nameColor, "A pressed key's name has a color of its own.");
    assert.ok(contrastRatio(toRgb(nameColor), toRgb(white.match(/#\w+/g).at(-1))) >= 4.5, "The name stands at the end of the gradient.");
});

test("the keys' colors are a tint under their names, and next and pressed keys stand out from every one of them", async () => {
    const rules = await readRules();
    const toOklab = color => {
        const [red, green, blue] = color.map(channel => channel / 255)
            .map(channel => channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4);
        const l = Math.cbrt(0.4122214708 * red + 0.5363325363 * green + 0.0514459929 * blue);
        const m = Math.cbrt(0.2119034982 * red + 0.6806995451 * green + 0.1073969566 * blue);
        const s = Math.cbrt(0.0883024619 * red + 0.2817188376 * green + 0.6299787005 * blue);
        return [
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s,
        ];
    };
    const distance = (first, second) => Math.hypot(...toOklab(first).map((value, index) => value - toOklab(second)[index]));
    const gradientDistance = (tint, stops) => stops.reduce((sum, [stop]) => sum + distance(tint, toRgb(stop)), 0) / stops.length;

    const share = Number(declarationsOf(rules, ".full-piano-keyboard-colored .piano-key")
        .match(/--key-tint:\s*color-mix\(in srgb, var\(--key-color\) (\d+)%, transparent\);/)[1]) / 100;
    assert.equal(share, 0.98);
    for (const { kind, pitchClasses } of [
        { kind: "white", pitchClasses: [0, 2, 4, 5, 7, 9, 11] },
        { kind: "black", pitchClasses: [1, 3, 6, 8, 10] },
    ]) {
        const key = declarationsOf(rules, `.piano-key-${kind}`);
        assert.match(key, /background:\s*linear-gradient\(var\(--key-tint, transparent\) 0 0\),/, "Without the option there is no tint.");
        const face = toRgb(key.match(/(#\w+) (?:18|55)%/)[1]);
        const state = name => declarationsOf(rules, `.piano-key-${kind}.piano-key-${name}`);
        const [next, active] = ["next", "active"].map(name => [...state(name).match(/background:\s*linear-gradient\((.*)\);/)[1].matchAll(/#\w+/g)]);
        assert.match(state("next"), /box-shadow:\s*inset 0 -0\.\d+rem 0 #f5a524/);
        assert.match(state("active"), /box-shadow:\s*inset 0 0 0\.55rem #fff/);
        assert.match(state("active"), /transform:\s*translateY\(0\.\d+rem\)/);

        for (const pitchClass of pitchClasses) {
            const [fill, label] = pianoPitchClassColors[pitchClass];
            const tint = toRgb(fill).map((channel, index) => channel * share + face[index] * (1 - share));
            const where = `${kind} key, pitch class ${pitchClass}`;
            assert.ok(distance(tint, face) >= 0.05, `${where}: the color can be seen`);
            // The feedback spans the whole face with a vertical gradient and has distinct edges or movement.
            assert.ok(gradientDistance(tint, next) >= 0.12, `${where}: next keys stand out`);
            assert.ok(gradientDistance(tint, active) >= 0.15, `${where}: pressed keys stand out`);
            assert.ok(contrastRatio(tint, toRgb(label)) >= 4.5, `${where}: its name can be read`);
        }
    }
});
