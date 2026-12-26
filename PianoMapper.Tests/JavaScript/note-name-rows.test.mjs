import assert from "node:assert/strict";
import test from "node:test";
import { findFreeRow, findFreeRowAbove, getNameBox, spreadCrowdedNames } from "../../PianoMapper.Web/wwwroot/js/note-name-rows.js";

// A name is as wide as its size and has ink from 0.15 to 0.9 of it under its place, about as in a system font.
const createName = (text, x, y = 100, size = 8, overrides = {}) => ({
    text, x, offset: 0, y, size, normalSize: 16, isSquashed: false, width: 1, inkTop: 0.15, inkBottom: 0.9, ...overrides,
});
const run = (count, distance, size = 8, texts = 1) => Array.from({ length: count }, (_, index) =>
    Array.from({ length: texts }, (_, row) => createName(`${index}.${row}`, 50 + (index * distance), 100 + (row * 17), size)));

function boxesOf(columns, spread) {
    return columns.flat().map(name => {
        const placed = { ...name, ...spread.get(name) };
        return { name, size: placed.size, row: placed.y, ...getNameBox(placed) };
    });
}

function assertClear(boxes) {
    for (const [index, box] of boxes.entries()) {
        for (const other of boxes.slice(index + 1)) {
            assert.ok(
                box.right < other.left || box.left > other.right || box.bottom < other.top || box.top > other.bottom,
                `${box.name.text} and ${other.name.text}`);
        }
    }
}

test("names with room for them stay as they are", () => {
    const columns = [...run(3, 40, 16), [createName("late", 200, 100, 16)]];

    assert.equal(spreadCrowdedNames(columns, { bottom: 200 }).size, 0);
});

test("names that touch in one row shrink in it when they stay large enough", () => {
    const columns = run(4, 14, 16);
    const spread = spreadCrowdedNames(columns, { bottom: 200 });
    const boxes = boxesOf(columns, spread);

    assertClear(boxes);
    assert.deepEqual(new Set(boxes.map(box => box.row)), new Set([100]));
    assert.ok(boxes.every(box => box.size >= 10 && box.size < 14));
});

for (const [distance, rows] of [[6.4, 2], [3.2, 4]]) {
    test(`names ${distance} px apart take turns in ${rows} rows, each under its note`, () => {
        const columns = run(16, distance);
        const spread = spreadCrowdedNames(columns, { bottom: 160 });
        const boxes = boxesOf(columns, spread);

        assertClear(boxes);
        assert.ok(new Set(boxes.map(box => box.row)).size >= rows);
        assert.ok(boxes.every(box => box.size >= 10), `${boxes[0].size}`);
        assert.equal(new Set(boxes.map(box => box.size)).size, 1, "all of them in one size");
        for (const { name } of boxes) {
            assert.equal(spread.get(name).offset, 0);
        }
        assert.equal(boxes[0].row, 100, "the first one stays in the first row");
    });
}

test("with a limit of two rows, the texts that have no room in them are left out", () => {
    const columns = run(16, 3.2);
    const boxes = boxesOf(columns.filter(([name]) => spreadCrowdedNames(columns, { bottom: 160, mostRows: 2 }).get(name) !== null),
        spreadCrowdedNames(columns, { bottom: 160, mostRows: 2 }));

    assertClear(boxes);
    assert.equal(new Set(boxes.map(box => box.row)).size, 2);
    assert.ok(boxes.length >= 8 && boxes.length < 16, `${boxes.length} of 16`);
});

test("the names of a chord stay together, the highest on top", () => {
    const columns = run(8, 7, 8, 2);
    const spread = spreadCrowdedNames(columns, { bottom: 160 });
    const boxes = boxesOf(columns, spread);

    assertClear(boxes);
    for (let index = 0; index < boxes.length; index += 2) {
        assert.ok(Math.abs(boxes[index + 1].row - boxes[index].row - boxes[index].size) < 1e-9);
    }
});

test("names in more rows stay off the notes below and above the end of their room", () => {
    const columns = run(8, 6.4);
    const obstacle = { left: 60, right: 72, top: 119, bottom: 128 };
    const spread = spreadCrowdedNames(columns, { bottom: 130, getObstacles: () => [obstacle] });
    const boxes = boxesOf(columns, spread);

    assertClear([...boxes, { ...obstacle, name: { text: "a note" } }]);
    assert.ok(boxes.every(box => box.bottom <= 130));
});

test("no name goes past a note of the staff below, where it would read as that staff's", () => {
    const columns = run(8, 6.4);
    const obstacle = { left: 60, right: 72, top: 112, bottom: 118 };
    const spread = spreadCrowdedNames(columns, { bottom: 160, getObstacles: () => [obstacle] });

    for (const box of boxesOf(columns.filter(([name]) => spread.get(name) !== null), spread)) {
        assert.ok(box.right < obstacle.left || box.left > obstacle.right || box.bottom < obstacle.top, box.name.text);
    }
});

test("names with too little room under their first row also use the room over it, up to what is there", () => {
    const columns = run(16, 4);
    const stem = { left: 80, right: 81, top: 0, bottom: 95 };
    const room = { bottom: 118, getObstacles: () => [stem] };
    const without = boxesOf(columns, spreadCrowdedNames(columns, room));
    const boxes = boxesOf(columns, spreadCrowdedNames(columns, { ...room, top: 70 }));

    assert.ok(without.some(box => box.size < 8));
    assertClear([...boxes, { ...stem, name: { text: "a stem" } }]);
    assert.ok(boxes.every(box => box.size >= 8 && box.top >= 70 && box.bottom <= 118));
    assert.ok(boxes.some(box => box.row < 100));
});

test("crowded names keep the first row only in a size that is clear of what is just under it", () => {
    // Names of 8 px end at 107.2, over the fingering at 109. In 12 px they would run into it.
    const columns = run(8, 7);
    const fingering = { left: 40, right: 110, top: 109, bottom: 120 };
    const boxes = boxesOf(columns, spreadCrowdedNames(columns, { top: 85, bottom: 160, getObstacles: () => [fingering] }));

    assertClear([...boxes, { ...fingering, name: { text: "a fingering" } }]);
    assert.ok(boxes.every(box => box.size >= 8));
});

test("a crowded name in a lower row than the others, under a note, does not go up into that note", () => {
    const columns = run(4, 9, 12);
    columns[2][0].y = 112;
    const note = { left: 62, right: 74, top: 90, bottom: 110 };
    const boxes = boxesOf(columns, spreadCrowdedNames(columns, { top: 85, bottom: 160, getObstacles: () => [note] }));

    assertClear([...boxes.slice(2, 3), { ...note, name: { text: "a note" } }]);
    assertClear(boxes);
});

test("a single name beside a chord shrinks next to its top name instead of moving down", () => {
    const columns = [[createName("A4", 50, 100, 16), createName("C4", 50, 117, 16)], [createName("D4", 64, 100, 16)]];
    const boxes = boxesOf(columns, spreadCrowdedNames(columns, { bottom: 160 }));

    assertClear(boxes);
    assert.equal(boxes[2].row, 100);
});

test("a crowded measure leaves its neighbours alone and stays clear of them", () => {
    const crowded = run(6, 6.4);
    const neighbour = [createName("next", 95, 100, 16)];
    const spread = spreadCrowdedNames([...crowded, neighbour], { bottom: 160, barlines: [{ x: 90, left: 89.5, right: 90.5 }] });

    assert.equal(spread.has(neighbour[0]), false);
    assertClear(boxesOf([...crowded, neighbour], spread));
});

test("names next to a barline move just clear of it", () => {
    const columns = [[createName("a", 86)], [createName("b", 93)], [createName("c", 97)]];
    const spread = spreadCrowdedNames(
        columns, { bottom: 160, barlines: [{ x: 90, left: 89.5, right: 90.5, top: 0, bottom: 300 }] });
    const boxes = boxesOf(columns, spread);

    assertClear(boxes);
    assert.ok(boxes[0].right <= 89.5 && boxes[1].left >= 90.5 && boxes[2].left >= 90.5);
});

test("names under a staff stay under their notes next to a barline that ends above them", () => {
    const columns = [[createName("a", 86)], [createName("b", 93)], [createName("c", 97)]];
    const spread = spreadCrowdedNames(
        columns, { bottom: 160, barlines: [{ x: 90, left: 89.5, right: 90.5, top: 0, bottom: 95 }] });

    assertClear(boxesOf(columns, spread));
    assert.ok([...spread.values()].every(({ offset }) => offset === 0));
});

test("small names squeezed by their neighbours take more rows to be readable, and others keep their size", () => {
    const squashed = run(8, 6, 4).map(column => column.map(name => ({ ...name, isSquashed: true })));
    const small = run(8, 6, 4);

    assert.ok(boxesOf(squashed, spreadCrowdedNames(squashed, { bottom: 160 })).every(box => box.size >= 8));
    assert.equal(spreadCrowdedNames(small, { bottom: 160 }).size, 0);
});

test("a whole measure of names squeezed below a comfortable size takes more rows, but not for a few of them", () => {
    const tight = run(8, 9.5, 8.5).map(column => column.map(name => ({ ...name, isTight: true })));
    const [wide, ...others] = tight;

    const boxes = boxesOf(tight, spreadCrowdedNames(tight, { bottom: 160 }));
    assertClear(boxes);
    assert.ok(boxes.every(box => box.size >= 10));
    assert.equal(new Set(boxes.map(box => box.row)).size, 2);
    assert.equal(spreadCrowdedNames([[{ ...wide[0], isTight: false }], ...others], { bottom: 160 }).size, 0);
    assert.equal(spreadCrowdedNames(tight, { bottom: 115 }).size, 0, "Two rows here would not make them comfortable.");
});

test("names that find no room at the smallest readable size are left out, not printed over another", () => {
    const columns = run(12, 2);
    const spread = spreadCrowdedNames(columns, { bottom: 112 });
    const shown = columns.map(([name]) => [name]).filter(([name]) => spread.get(name) !== null);

    assertClear(boxesOf(shown, spread));
    assert.ok(shown.length > 1 && shown.length < columns.length);
    assert.equal(shown[0][0], columns[0][0]);
});

test("a single name goes to the first free row under its own", () => {
    const name = createName("held", 50, 100, 10);
    const taken = [name, { ...name, y: 110 }].map(getNameBox);

    assert.equal(findFreeRow(name, [], 160), 100);
    assert.equal(findFreeRow(name, taken, 160), 120);
    assert.equal(findFreeRow(name, taken, 125), undefined);
    assert.equal(findFreeRowAbove(name, taken, 80), 90);
    assert.equal(findFreeRowAbove(name, taken, 92), undefined);
});

test("all names of a measure have one size when only its first ones touch", () => {
    const columns = [50, 60, 73, 86, 99].map(x => [createName(`${x}`, x, 100, 10.5)]);
    const spread = spreadCrowdedNames(columns, { bottom: 160 });

    assert.equal(spread.size, columns.length);
    assert.equal(new Set([...spread.values()].map(({ size }) => size)).size, 1);
});

test("a name stays in the first row where a slur runs through it, as before", () => {
    const columns = [[createName("A4", 50, 100, 16), createName("C4", 50, 117, 16)], [createName("D4", 64, 100, 16)]];
    const slur = { left: 58, right: 90, top: 95, bottom: 120 };
    const spread = spreadCrowdedNames(columns, { bottom: 160, getObstacles: () => [slur] });

    assertClear(boxesOf(columns, spread));
    assert.ok([...spread.values()].every(place => place.size >= 10));
});

test("names keep off a slur, but go over one rather than being left out", () => {
    const columns = run(16, 4);
    const slurAt = (top, isThin) => ({
        bottom: 160, getObstacles: () => [{ left: 40, right: 130, top, bottom: top + 4, isThin }] });
    const clear = boxesOf(columns, spreadCrowdedNames(columns, slurAt(135, true)));

    assert.ok(clear.every(box => box.bottom < 135));
    assert.ok([...spreadCrowdedNames(columns, slurAt(112, false)).values()].includes(null));
    assertClear(boxesOf(columns, spreadCrowdedNames(columns, slurAt(112, true))));
});

test("the names of a chord that grow stay over the staff below", () => {
    const chord = ["F5", "E5", "D5", "C5"].map((text, row) =>
        createName(text, 50, 100 + (row * 10), 9, { isSquashed: true }));
    const columns = [chord, [createName("G4", 62, 100, 16)]];
    const boxes = boxesOf(columns, spreadCrowdedNames(columns, { bottom: 140 }));

    assertClear(boxes);
    assert.ok(boxes.every(box => box.bottom <= 140));
});

test("a measure drawn again gets the same places, and new ones when something around it changes", () => {
    const place = (obstacles, count = 16) => {
        const columns = run(count, 4);
        const spread = spreadCrowdedNames(columns, { bottom: 160, getObstacles: () => obstacles });
        return columns.flat().map(name => spread.get(name));
    };
    const note = { left: 60, right: 72, top: 119, bottom: 128 };
    const alone = place([]);

    assert.deepEqual(place([]), alone);
    assert.notDeepEqual(place([note]), alone);
    assert.equal(place([], 17).length, 17);
    assert.deepEqual(place([]), alone);
});
