// Number inputs accept decimal, sign, and exponent characters even with step="1".
// Keep native stepping and allow clearing a field while editing; its change handler clamps the committed value.
document.addEventListener("beforeinput", event => {
    if (event.target.matches("input[data-positive-integer]") && event.data !== null && !/^[0-9]+$/.test(event.data)) {
        event.preventDefault();
    }
});
