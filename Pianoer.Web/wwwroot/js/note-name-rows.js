// Note names under a crowded stretch of a staff. One row holds names as far apart as they are wide. Closer ones take turns in
// several rows, each still under its own note: as few rows as show them in a comfortable size, or else the largest size that
// fits. Fingerings over a staff take turns in the same way, upside down. Everything here is in CSS pixels.

export const comfortableSize = 10;
export const readableSize = 8;
const smallestSize = 6;
// In several rows, larger names than this would only reach farther away from their notes.
const largestSizeInTurns = 12;
const sizeStep = 0.5;
const mostRowsAbove = 6;
// The ink of a name is about three quarters of its size high, so rows this far apart have a quarter of it between them.
const rowDistanceInSizes = 1;
const gapPixels = 1.5;
const barlineGapPixels = 2;
// Free play draws its whole row again for every key, and only the measure being played has new names.
const recentLayouts = [];
const recentLayoutLimit = 20;

/**
 * Finds the names that touch or overlap, or that are squashed (their neighbours squeezed them below a readable size), and
 * places those of each measure again. A measure whose names are all tight (squeezed below a comfortable size) is placed
 * again too when that makes them comfortable: in one row they would be smaller than in a more crowded measure beside it.
 *
 * `columns` holds the names of one staff from left to right, those of one moment together from the top down. A name has the
 * `x` of its note, how far its centre is `offset` from it, the `y` of its row, its `size` and `normalSize`, whether it
 * `isSquashed` or `isTight`, and, for a size of one pixel, its `width`, `inkTop` and `inkBottom`. The rest is the room they
 * have: between `top` and `bottom`, on their side of the `barlines`, off the boxes that `getObstacles` returns, and in
 * `mostRows` rows beside each other. Without a `top` none goes over the first row.
 *
 * Returns the new `size`, `offset` and `y` of each name that changes, or null for one that has no room at all.
 */
export function spreadCrowdedNames(
    columns, { top = Infinity, bottom, barlines = [], getObstacles = () => [], mostRows = Infinity }) {
    const spread = new Map();
    const boxes = columns.map(column => column.map(getNameBox));
    const crowded = findCrowdedColumns(columns, boxes);
    const measures = groupByMeasure(columns, crowded, barlines);
    if (measures.length === 0) {
        return spread;
    }

    const waiting = new Set(measures.flat());
    const highest = Math.min(top, ...boxes.map(([box]) => box.top));
    const obstacles = getObstacles().filter(box => box.bottom > highest && box.top < bottom);
    for (const measure of measures) {
        measure.forEach(index => waiting.delete(index));
        const run = measure.map(index => columns[index]);
        const names = boxes.filter((_, index) => !waiting.has(index) && !measure.includes(index)).flat();
        const layout = getLayout(run, { top, bottom, barlines, obstacles, names, mostRows });
        if (!measure.some(index => crowded[index]) && layout.size < comfortableSize) {
            continue;
        }

        measure.forEach((index, position) => {
            const places = layout.columns[position];
            columns[index].forEach((name, row) =>
                spread.set(name, places ? { size: layout.size, offset: places[row].offset, y: places[row].y } : null));
            boxes[index] = places?.map(place => place.box) ?? [];
        });
    }

    return spread;
}

/**
 * The first row, from its own down, where a name is clear of the boxes that are `taken`, or undefined without any over
 * `bottom`.
 */
export function findFreeRow(name, taken, bottom) {
    for (let { y } = name; y + (name.size * name.inkBottom) <= bottom; y += name.size * rowDistanceInSizes) {
        const box = getNameBox({ ...name, y });
        if (!taken.some(other => isTouching(box, other))) {
            return y;
        }
    }

    return undefined;
}

/** The same from the row over its own one up, or undefined without any under `top`. */
export function findFreeRowAbove(name, taken, top) {
    const distance = name.size * rowDistanceInSizes;
    for (let y = name.y - distance; y + (name.size * name.inkTop) >= top; y -= distance) {
        const box = getNameBox({ ...name, y });
        if (!taken.some(other => isTouching(box, other))) {
            return y;
        }
    }

    return undefined;
}

export function getNameBox({ x, offset, y, size, width, inkTop, inkBottom }) {
    return {
        left: x + offset - (size * width / 2),
        right: x + offset + (size * width / 2),
        top: y + (size * inkTop),
        bottom: y + (size * inkBottom),
    };
}

function isTouching(box, other, verticalGap = 0) {
    return box.left < other.right + 1 && box.right + 1 > other.left &&
        box.top < other.bottom + verticalGap && box.bottom + verticalGap > other.top;
}

function findCrowdedColumns(columns, boxes) {
    const crowded = columns.map(column => column.some(name => name.isSquashed));
    const widest = Math.max(...boxes.flat().map(box => box.right - box.left));
    for (let index = 0; index < columns.length; index++) {
        const reach = Math.max(...boxes[index].map(box => box.right)) + widest;
        for (let next = index + 1; next < columns.length && columns[next][0].x < reach; next++) {
            if (boxes[index].some(box => boxes[next].some(other => isTouching(box, other)))) {
                crowded[index] = true;
                crowded[next] = true;
            }
        }
    }

    return crowded;
}

// The columns of each measure with a crowded one in it, or with tight names only. All its names change together, so that it has one look.
function groupByMeasure(columns, crowded, barlines) {
    const measures = new Map();
    columns.forEach(([{ x }], index) => {
        const measure = barlines.filter(barline => barline.x < x).length;
        if (!measures.has(measure)) {
            measures.set(measure, []);
        }
        measures.get(measure).push(index);
    });
    return [...measures.values()].filter(indexes =>
        indexes.some(index => crowded[index]) || indexes.every(index => columns[index].every(name => name.isTight)));
}

// The layout for a measure's names, or the one found before for the same names with the same things around them.
function getLayout(run, room) {
    const all = run.flat();
    const left = Math.min(...all.map(({ x, normalSize, width }) => x - (normalSize * width)));
    const right = Math.max(...all.map(({ x, normalSize, width }) => x + (normalSize * width)));
    const isInReach = box => box.right > left && box.left < right;
    const reached = {
        ...room,
        barlines: room.barlines.filter(isInReach),
        obstacles: room.obstacles.filter(isInReach),
        names: room.names.filter(isInReach),
    };
    const values = [
        room.top, room.bottom, room.mostRows, reached.barlines.length, reached.obstacles.length,
        ...run.map(column => column.length),
        ...all.flatMap(({ x, y, size, normalSize, width, inkTop, inkBottom }) =>
            [x, y, size, normalSize, width, inkTop, inkBottom]),
        ...[...reached.barlines, ...reached.obstacles, ...reached.names].flatMap(box =>
            [box.x, box.left, box.right, box.top, box.bottom, box.isThin]),
    ];
    const known = recentLayouts.find(recent =>
        recent.values.length === values.length && recent.values.every((value, index) => value === values[index]));
    if (known) {
        return known.layout;
    }

    const layout = findLayout(run, reached);
    recentLayouts.push({ values, layout });
    if (recentLayouts.length > recentLayoutLimit) {
        recentLayouts.shift();
    }

    return layout;
}

// Tries one row, then more of them under it. Only where those have too little room do names also go over the first row, and
// only where they have none, over a thin line such as a slur, which leaves them readable.
function findLayout(run, room) {
    const thickObstacles = room.obstacles.filter(box => !box.isThin);
    return findClearLayout(run, room) ?? findClearLayout(run, { ...room, obstacles: thickObstacles }) ?? {
        size: smallestSize,
        columns: placeColumns(getRows(run, { ...room, obstacles: thickObstacles }), {
            rowsAbove: 0, turns: room.mostRows, size: smallestSize, leavesOut: true,
        }),
    };
}

function findClearLayout(run, room) {
    const rows = getRows(run, room);
    let best;
    const highest = Math.min(mostRowsAbove, room.mostRows - 1);
    for (let rowsAbove = 0; rowsAbove <= highest && !(best?.size >= readableSize); rowsAbove++) {
        best = findLargestLayout(rows, rowsAbove, best);
    }

    return best;
}

function getRows(run, { top, bottom, barlines, obstacles, names, mostRows }) {
    const all = run.flat();
    const firstRowY = Math.min(...all.map(name => name.y));
    const crossedBarlines = barlines.filter(barline => !(barline.bottom <= firstRowY));
    return {
        firstRowY,
        top,
        bottom,
        mostTurns: Math.min(run.length + 1, mostRows),
        tallest: Math.max(...run.map(column => column.length)),
        largestSize: Math.min(...all.map(name => name.normalSize)),
        columns: run.map(column => ({
            column,
            barlines: crossedBarlines.filter(barline => isNear(column, barline)),
            obstacles: obstacles.filter(box => isNear(column, box)),
            names: names.filter(box => isNear(column, box)),
        })),
    };
}

// Whether a box can be in the way of a column's names at their largest.
function isNear(column, box) {
    return column.some(({ x, normalSize, width }) =>
        box.right > x - (normalSize * width) && box.left < x + (normalSize * width));
}

function findLargestLayout(rows, rowsAbove, best) {
    for (let turns = 1; turns <= rows.mostTurns; turns++) {
        const largest = turns === 1 ? rows.largestSize : Math.min(largestSizeInTurns, rows.largestSize);
        for (let size = best ? best.size + sizeStep : smallestSize; size <= largest; size += sizeStep) {
            const columns = placeColumns(rows, { rowsAbove, turns, size });
            if (!columns) {
                break;
            }

            best = { size, columns };
        }

        const nextRows = ((turns + 1) * rows.tallest) - rowsAbove;
        if (best?.size >= comfortableSize || rows.firstRowY + (nextRows * smallestSize * rowDistanceInSizes) > rows.bottom) {
            break;
        }
    }

    return best;
}

// Each column takes the first rows that are free under its notes, so that a run steps down and starts over. In one turn, all
// start in the first row. Returns undefined when a column finds none, unless it `leavesOut` those.
function placeColumns(rows, { rowsAbove, turns, size, leavesOut = false }) {
    const rowDistance = size * rowDistanceInSizes;
    const rowEnds = [];
    const placed = [];
    for (const { column, barlines, obstacles, names } of rows.columns) {
        const offset = getBarlineOffset(column, size, barlines);
        const boxes = column.map(name => getNameBox({ ...name, size, offset, y: rows.firstRowY }));
        const [highest, lowest] = getOpenRows(column, boxes, obstacles, rows, rowDistance);
        const last = Math.min(
            lowest - column.length + 1,
            turns === 1 && rowsAbove === 0 ? 0 : (turns * rows.tallest) - rowsAbove - column.length);
        const isFree = first => boxes.every((box, index) =>
            box.left >= (rowEnds[first + index + mostRowsAbove] ?? -Infinity) + gapPixels &&
            !names.some(other => isTouching(moveDown(box, (first + index) * rowDistance), other, 1)));
        let first = Math.max(highest, -rowsAbove);
        while (first <= last && !isFree(first)) {
            first++;
        }

        if (first > last) {
            if (!leavesOut) {
                return undefined;
            }

            placed.push(undefined);
            continue;
        }

        placed.push(boxes.map((box, index) => {
            const distance = (first + index) * rowDistance;
            rowEnds[first + index + mostRowsAbove] = box.right;
            return { offset, y: rows.firstRowY + distance, box: moveDown(box, distance) };
        }));
    }

    return placed;
}

// The rows that a column can use around the first one. Past a note, a name would read as one of that note's staff. Where the
// column has its names now, nothing keeps them out.
function getOpenRows(column, boxes, obstacles, { firstRowY, top, bottom }, rowDistance) {
    const left = Math.min(...boxes.map(box => box.left));
    const right = Math.max(...boxes.map(box => box.right));
    let ceiling = top;
    let floor = bottom;
    for (const box of obstacles) {
        if (box.left >= right + 1 || box.right + 1 <= left) {
            continue;
        }

        if (box.top >= boxes[0].top) {
            floor = Math.min(floor, box.top - 1);
        } else {
            ceiling = Math.max(ceiling, box.bottom + 1);
        }
    }

    const getLastRow = end => Math.floor((end - boxes[0].bottom) / rowDistance);
    const lowestNow = Math.max(...column.map(name => getNameBox(name).bottom));
    return [
        Math.min(Math.ceil((ceiling - boxes[0].top) / rowDistance), Math.ceil((column[0].y - firstRowY) / rowDistance)),
        Math.max(getLastRow(floor), Math.min(boxes.length - 1, getLastRow(lowestNow))),
    ];
}

function moveDown(box, distance) {
    return { ...box, top: box.top + distance, bottom: box.bottom + distance };
}

// How far the names of a column move together to clear a barline, to the side that their notes are on.
function getBarlineOffset(column, size, barlines) {
    if (barlines.length === 0) {
        return 0;
    }

    const xs = column.map(name => name.x);
    const center = (Math.min(...xs) + Math.max(...xs)) / 2;
    for (const { x, left, right } of barlines) {
        const offset = center >= x
            ? Math.max(0, ...column.map(name => right + barlineGapPixels + (size * name.width / 2) - name.x))
            : Math.min(0, ...column.map(name => left - barlineGapPixels - (size * name.width / 2) - name.x));
        if (offset !== 0) {
            return offset;
        }
    }

    return 0;
}
