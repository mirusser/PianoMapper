import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const stylesheetUrl = new URL("../../PianoMapper.Web/wwwroot/css/app.css", import.meta.url);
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

test("page, cards and boxes share their insets", async () => {
    const rules = await readRules();
    const padding = selector => declarationsOf(rules, selector).match(/(?<![\w-])padding:\s*([^;]*);/)?.[1];

    assert.match(padding("main"), /var\(--page-inset\)/);
    for (const card of [".control-card", ".score-card", ".visualization-panel", ".visualization-help"]) {
        assert.match(padding(card) ?? "", /var\(--card-inset\)/, card);
    }
    for (const box of [".section-box", ".timing-section", ".learning-disclosure", ".fingering-editor"]) {
        assert.match(padding(box) ?? "", /var\(--box-inset\)/, box);
    }

    const menu = declarationsOf(rules, ".panel-menu");
    assert.match(menu, /left:\s*var\(--page-inset\);/);
    assert.match(menu, /width:[^;]*var\(--page-inset\)/);
});

test("in a narrow window the card is the only bordered layer", async () => {
    const rules = await readRules();
    const insets = declarationsOf(rules, ":root", narrowWindow);

    assert.match(insets, /--page-inset:\s*0\.25rem;/);
    assert.match(insets, /--card-inset:\s*0\.5rem;/);

    for (const box of [
        ".section-box",
        ".timing-section",
        ":where(.control-card, .score-card, .visualization-panel) .learning-disclosure",
        ".fingering-editor",
        ".manual-metronome-section .metronome-controls",
    ]) {
        const declarations = declarationsOf(rules, box, narrowWindow);
        assert.match(declarations, /(?<![\w-])padding:\s*0;/, box);
        assert.match(declarations, /(?<![\w-])border:\s*0;/, box);
        assert.match(declarations, /background:\s*none;/, box);
    }
});

test("in a narrow window the message fills its row, whatever its length, with its close button at the right end", async () => {
    const message = declarationsOf(await readRules(), ".status-chip", narrowWindow);

    assert.match(message, /position:\s*static;/);
    assert.doesNotMatch(message, /(?<![\w-])width:/);
    assert.match(message, /max-width:\s*none;/);
    assert.match(message, /justify-content:\s*space-between;/);
});

test("the play surface's focus outline fits the page inset", async () => {
    const focus = declarationsOf(await readRules(), ".play-surface:focus-visible");

    assert.match(focus, /outline-offset:[^;]*var\(--page-inset\) - 3px/);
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
    for (const row of [".grand-staff-header .run-bar-command", ".grand-staff-header > .controls > .controls"]) {
        assert.match(declarationsOf(rules, row, phone), /grid-column:\s*1 \/ -1;/, row);
    }
});

// A grade comes and goes during a run; the staff under the header must not move with it.
test("on a phone the staff header keeps the grade's row at one height, with or without a grade", async () => {
    const rules = await readRules();
    const rows = declarationsOf(rules, ".grand-staff-header", phone).match(/grid-template-rows:\s*auto ([\d.]+)rem;/);

    assert.ok(Number(rows?.[1]) * 16 >= 18, "the grade is 18 px tall");
    for (const cell of [".grand-staff-header .panel-context", ".grand-staff-header .run-bar-grade"]) {
        assert.match(declarationsOf(rules, cell, phone), /grid-row:\s*2;/, cell);
    }
});

// Browser/staff-controls.mjs measures both of these in a browser.
test("the staff's own buttons keep their place whatever the run bar shows", async () => {
    const rules = await readRules();
    const twoRows = "@media (32rem < width <= 68rem)";

    assert.match(declarationsOf(rules, ".grand-staff-header > .controls"), /flex:\s*none;/);
    assert.match(declarationsOf(rules, ".grand-staff-header::after", twoRows), /flex-basis:\s*100%;/);
    assert.match(declarationsOf(rules, ".grand-staff-header > .controls > .controls", twoRows), /margin-left:\s*auto;/);
});

test("on a phone the measure buttons share the panel's width, without the keyboard's keys", async () => {
    const rules = await readRules();

    assert.match(declarationsOf(rules, ".score-page-navigation", touchOrNarrow), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, ".score-page-navigation kbd", touchOrNarrow), /display:\s*none;/);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("on a phone every row of Staff view is as wide as the panel", async () => {
    const rules = await readRules();
    const tile = ".staff-view-options > :is(.control-checkbox, .timing-field)";

    assert.match(declarationsOf(rules, ".view-option-controls > :is(.control-checkbox, .timing-field)", narrowWindow), /flex:\s*1 1 auto;/);
    assert.match(declarationsOf(rules, tile, narrowWindow), /flex-basis:\s*30%;/);
    assert.match(declarationsOf(rules, tile, phone), /flex-basis:\s*40%;/);
    assert.match(declarationsOf(rules, ".staff-view-options > .octave-controls", narrowWindow), /flex-basis:\s*100%;/);
    assert.match(declarationsOf(rules, ".octave-picker", narrowWindow), /flex:\s*1;/);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("on a phone every row of Loaded score's buttons is as wide as the card", async () => {
    const rules = await readRules();
    const onItsSide = "@media (32rem < width <= 56rem) and (pointer: coarse)";

    assert.match(declarationsOf(rules, ".loaded-score-top > button", touchOrNarrow), /flex:\s*1;/);
    assert.match(declarationsOf(rules, ".loaded-score-card .controls", touchOrNarrow), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, ".loaded-score-card .controls", onItsSide), /grid-template-columns:\s*repeat\(4, minmax\(0, 1fr\)\);/);
    for (const button of [".loaded-score-card .controls > .button-primary", ".practice-panel > .controls > button"]) {
        assert.match(declarationsOf(rules, button, touchOrNarrow), /grid-column:\s*span 2;/, button);
    }
    assert.match(declarationsOf(rules, ".loaded-score-card .control-grid", onItsSide), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
});

test("on a phone the practice buttons leave out their shortcuts, as Play leaves out its key", async () => {
    const rules = await readRules();

    for (const shortcut of [".loaded-score-card kbd", ".practice-panel .shortcut-hint"]) {
        assert.match(declarationsOf(rules, shortcut, touchOrNarrow), /display:\s*none;/, shortcut);
        assert.doesNotMatch(declarationsOf(rules, shortcut), /display:/, shortcut);
    }
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("on a phone Save score and Refresh share the width that the list's pages leave them", async () => {
    const rules = await readRules();
    const buttons = declarationsOf(rules, ".saved-score-bar > .controls", touchOrNarrow);

    assert.match(buttons, /flex:\s*1;/);
    assert.match(buttons, /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, ".saved-score-pagination", phone), /flex-basis:\s*100%;/);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("on a phone every group of buttons in Fingering tools is as wide as its column", async () => {
    const rules = await readRules();
    const onItsSide = "@media (32rem < width <= 60rem) and (pointer: coarse)";
    const group = declarationsOf(rules, ".fingering-editor .controls", touchOrNarrow);

    assert.match(group, /grid-auto-columns:\s*minmax\(0, 1fr\);/);
    assert.match(group, /grid-auto-flow:\s*column;/);
    assert.match(declarationsOf(rules, ".fingering-editor .fingering-number-controls", touchOrNarrow), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    assert.match(declarationsOf(rules, ".fingering-number-controls > .controls", touchOrNarrow), /grid-column:\s*1 \/ -1;/);
    for (const columns of [".fingering-editor", ".fingering-tools-card .section-box > .control-grid"]) {
        assert.match(declarationsOf(rules, columns, onItsSide), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/, columns);
    }
    assert.match(declarationsOf(rules, ".fingering-editor", onItsSide), /column-gap:\s*0\.75rem;/, "Its columns line up with the ones above.");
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
test("on a phone every row of Device storage's buttons is as wide as its box", async () => {
    const rules = await readRules();
    const buttons = ".restore-preview > .controls:not(.view-option-controls)";

    assert.match(declarationsOf(rules, ".storage-card .section-box > button", touchOrNarrow), /justify-self:\s*stretch;/);
    assert.match(declarationsOf(rules, buttons, touchOrNarrow), /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\);/);
    // The progress of a restore takes the place of Cancel, which is off then.
    assert.match(declarationsOf(rules, `${buttons} > :not(.button-primary)`, touchOrNarrow), /grid-area:\s*1 \/ 2;/);
    assert.match(declarationsOf(rules, ".restore-preview button:has(+ .score-loading-indicator)", touchOrNarrow), /visibility:\s*hidden;/);
});

// Browser/staff-controls.mjs measures these rows in a browser.
test("on a phone Key options fills its row, beside the arrows and, when the phone is on its side, the next-key hint", async () => {
    const rules = await readRules();
    const toggle = ".panel-description > .disclosure-toggle";

    assert.match(declarationsOf(rules, toggle), /margin-left:\s*auto;/, "At the right on a computer, also without the hint.");
    assert.match(declarationsOf(rules, toggle, touchOrNarrow), /flex:\s*1 1 auto;/);
    assert.match(declarationsOf(rules, toggle, touchOrNarrow), /justify-content:\s*center;/);
    assert.match(declarationsOf(rules, ".panel-description > p:has(~ .disclosure-toggle)", phone), /flex-basis:\s*100%;/, "The hint has a row of its own.");
});

test("the tiles under a heading keep clear of it", async () => {
    const rules = await readRules();

    for (const row of [".practice-card .practice-feedback .controls", ".staff-exercise-options .controls"]) {
        assert.match(declarationsOf(rules, row), /margin-top:\s*0\.55rem;/, row);
    }
});

test("Start stands apart from the recommended level and the drill", async () => {
    const start = declarationsOf(await readRules(), ".note-reading-start-actions .button-primary");

    assert.match(start, /margin-bottom:\s*1\.05rem;/);
});

test("a closed sound view beside an open one is as tall as its heading", async () => {
    const closed = declarationsOf(await readRules(), ".analysis-card:not([open])");

    assert.match(closed, /align-self:\s*start;/);
});

test("the score drop zone's file input fills it, and touch screens read a tap line instead of the drop line", async () => {
    const rules = await readRules();
    const touchScreen = "@media (hover: none)";
    const input = declarationsOf(rules, ".score-drop-zone input");

    assert.match(declarationsOf(rules, ".score-drop-zone"), /position:\s*relative;/);
    assert.match(input, /position:\s*absolute;/);
    assert.match(input, /inset:\s*0;/);
    assert.match(input, /opacity:\s*0;/);
    assert.match(input, /cursor:\s*pointer;/);
    assert.match(declarationsOf(rules, ".score-drop-zone-touch"), /display:\s*none;/);
    assert.match(declarationsOf(rules, ".score-drop-zone-pointer", touchScreen), /display:\s*none;/);
    assert.match(declarationsOf(rules, ".score-drop-zone-touch", touchScreen), /display:\s*inline;/);
});

test("an import's progress stands over the drop zone's prompt, which keeps its room, so nothing moves", async () => {
    const rules = await readRules();

    for (const part of [".score-drop-zone-prompt", ".score-drop-zone-progress"]) {
        assert.match(declarationsOf(rules, part), /grid-area:\s*1 \/ 1;/, part);
    }
    assert.match(declarationsOf(rules, ".score-drop-zone:has(input:disabled) .score-drop-zone-prompt"), /visibility:\s*hidden;/);
    assert.doesNotMatch(declarationsOf(rules, ".score-drop-zone:has(input:disabled)"), /opacity/, "The progress is not faded.");
});

test("on a phone and in a narrow window the unsaved import's message takes a row above the buttons, in a box of its own where the bar has none", async () => {
    const rules = await readRules();

    for (const media of [touchOrNarrow, narrowWindow]) {
        const row = declarationsOf(rules, ".unsaved-import:not(:empty)", media);
        assert.match(row, /flex-basis:\s*100%;/, media);
        assert.match(row, /order:\s*-1;/, media);
    }
    assert.match(declarationsOf(rules, ".unsaved-import:not(:empty)", narrowWindow), /border:\s*1px solid/);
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
