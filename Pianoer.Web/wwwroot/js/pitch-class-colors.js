// [Fill, alternate fill, frame] by chromatic pitch class, starting at C: a note has the same color in every octave. The
// staff's note length bars use them in its dark and light mode.
export const darkPitchClassColors = [
    ["#5e3136", "#4a1f25", "#d07d86"], // C
    ["#6a3f30", "#562c1e", "#cf8166"], // C♯ / D♭
    ["#583915", "#442701", "#c38b4e"], // D
    ["#594a1d", "#463806", "#af9646"], // D♯ / E♭
    ["#3d4519", "#2c3304", "#92a153"], // E
    ["#234a2e", "#10381d", "#65ab77"], // F
    ["#19574b", "#004439", "#41ad97"], // F♯ / G♭
    ["#004a50", "#00383d", "#30abb5"], // G
    ["#1d5268", "#043f54", "#48a4cb"], // G♯ / A♭
    ["#264263", "#14304f", "#699cd7"], // A
    ["#45476f", "#33355b", "#8c91d7"], // A♯ / B♭
    ["#4e3559", "#3b2345", "#b184c4"], // B
];

export const lightPitchClassColors = [
    ["#ffd1d5", "#edb7bc", "#9e505a"], // C
    ["#ffc5b0", "#e4ab97", "#9e553b"], // C♯ / D♭
    ["#fedab5", "#e4c09c", "#935e1d"], // D
    ["#e5d39d", "#cbba84", "#81690e"], // D♯ / E♭
    ["#dde8b9", "#c3cd9f", "#677424"], // E
    ["#c4eecc", "#aad4b3", "#377d4c"], // F
    ["#a0e5d3", "#87caba", "#007f6b"], // F♯ / G♭
    ["#b0eef4", "#96d4d9", "#007d86"], // G
    ["#a2defb", "#89c4e0", "#02769b"], // G♯ / A♭
    ["#c4e5ff", "#abcaf0", "#3d6ea6"], // A
    ["#cad0ff", "#b1b6e9", "#6064a7"], // A♯ / B♭
    ["#f1d5ff", "#d7bce4", "#825895"], // B
];

const darkKeyLabel = "#20172d";
const lightKeyLabel = "#fff";

// [Fill, label] in the same pitch-class hue order, with more saturation and variation in brightness for the piano keys.
export const pianoPitchClassColors = [
    ["#de1949", lightKeyLabel], // C
    ["#b84b00", lightKeyLabel], // C♯ / D♭
    ["#ffb918", darkKeyLabel], // D
    ["#776200", lightKeyLabel], // D♯ / E♭
    ["#b9ed22", darkKeyLabel], // E
    ["#189b45", darkKeyLabel], // F
    ["#007e66", lightKeyLabel], // F♯ / G♭
    ["#4aebf4", darkKeyLabel], // G
    ["#005dbb", lightKeyLabel], // G♯ / A♭
    ["#2255ce", lightKeyLabel], // A
    ["#7a32b9", lightKeyLabel], // A♯ / B♭
    ["#e48cff", darkKeyLabel], // B
];
