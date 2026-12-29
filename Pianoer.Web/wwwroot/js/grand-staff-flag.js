// Outline of a note's flag (its tail), traced from an engraved reference eighth note: an open polygon that is filled rather
// than stroked, so it keeps the reference's thick root along the stem and its thin tail that hooks back towards the stem.
// Coordinates are flat x, y pairs in staff spaces, scaled so the reference's stem is as long as ours (3 staff spaces): x runs
// from 0 at the stem's right edge, y from 0 at the stem's end towards the notehead. It starts at the stem's end, runs along
// the outer edge to the tip and back along the inner edge to where the flag leaves the stem; the drawing closes it through
// the stem.
export const noteFlagLengthInStaffSpaces = 2.304;

export const noteFlagOutline = [
    0.000, 0.000, 0.010, 0.077, 0.086, 0.264, 0.222, 0.524,
    0.385, 0.764, 0.695, 1.164, 0.760, 1.284, 0.798, 1.384,
    0.817, 1.464, 0.830, 1.604, 0.815, 1.844, 0.780, 2.004,
    0.738, 2.124, 0.690, 2.224, 0.630, 2.300, 0.610, 2.304,
    0.590, 2.284, 0.590, 2.264, 0.656, 2.104, 0.694, 1.964,
    0.710, 1.664, 0.690, 1.504, 0.654, 1.404, 0.597, 1.304,
    0.536, 1.224, 0.450, 1.133, 0.345, 1.044, 0.170, 0.922,
    0.090, 0.884, 0.007, 0.864,
];
