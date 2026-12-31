using System.Globalization;

namespace Pianoer.Web.Components;

/// <summary>
/// An outline of a staff picture, so that it looks the same on a device without a music font; y points down. The rest and the
/// half note here are from the Noto Music font (SIL Open Font License), in font units. The others are the canvas's own
/// (<see cref="CanvasOutline"/>).
/// </summary>
internal sealed record StaffGlyph(string Outline, double Left, double Top, double Width, double Height)
{
    /// <summary>A sixteenth rest; its font puts zero on the staff's bottom line.</summary>
    internal static StaffGlyph SixteenthRest { get; } = new(
        "M251 -487Q230 -468 204 -459Q177 -452 151 -452Q108 -452 79 -474Q50 -498 50 -541Q50 -569 70 -588Q89 -608 121 -608Q150 -608 169 -589Q187 -571 187 -540Q187 -518 177 -501Q177 -495 189 -495Q230 -495 267 -541L319 -731Q298 -712 272 -703Q245 -696 219 -696Q176 -696 147 -718Q118 -742 118 -785Q118 -813 138 -832Q158 -852 189 -852Q219 -852 237 -832Q255 -814 255 -784Q255 -774 252 -763Q249 -753 245 -745Q245 -739 257 -739Q312 -739 362 -825L380 -825L191 -147L155 -147Z",
        Left: 50,
        Top: -852,
        Width: 330,
        Height: 705);

    /// <summary>The hollow head of a half note.</summary>
    internal static StaffGlyph HalfHead { get; } = new(
        "M50 -90Q50 -141 79 -181Q107 -222 153 -245Q199 -269 251 -269Q295 -269 321 -245Q347 -222 347 -179Q347 -130 321 -89Q295 -48 253 -23Q210 1 159 1Q111 1 81 -21Q50 -44 50 -90ZM105 -40Q140 -40 192 -69Q227 -89 256 -113Q284 -138 301 -162Q318 -187 318 -204Q318 -215 313 -222Q307 -230 293 -230Q274 -230 247 -218Q220 -206 191 -187Q161 -168 135 -145Q109 -123 93 -102Q77 -81 77 -66Q77 -56 85 -48Q92 -40 105 -40Z",
        Left: 50,
        Top: -269,
        Width: 297,
        Height: 270);

    /// <summary>The head of a whole note, in staff spaces: the two ellipses of the canvas's <c>wholeNoteHead</c>.</summary>
    internal static StaffGlyph WholeHead { get; } = new(
        "M0.844 0.029C0.834 0.324 0.448 0.549 -0.019 0.533C-0.485 0.516 -0.855 0.265 -0.844 -0.029C-0.834 -0.324 -0.448 -0.549 0.019 -0.533C0.485 -0.516 0.855 -0.265 0.844 0.029Z" +
        "M0.138 0.426C0.311 0.370 0.388 0.134 0.312 -0.101C0.235 -0.337 0.034 -0.482 -0.138 -0.426C-0.311 -0.370 -0.388 -0.134 -0.312 0.101C-0.235 0.337 -0.034 0.482 0.138 0.426Z",
        Left: -0.845,
        Top: -0.533,
        Width: 1.69,
        Height: 1.066);

    internal double WidthAt(double height) => Width * height / Height;

    /// <summary>
    /// For an outline in staff spaces: the SVG transform that starts its ink at <paramref name="left"/> and puts it on the line
    /// or space it belongs to.
    /// </summary>
    internal string PlaceOn(double left, double y, double space) => Place(left, y + Top * space, Height * space);

    /// <summary>The SVG transform that puts the glyph's ink at this place and size, or mirrors it upwards from there.</summary>
    internal string Place(double left, double top, double height, bool isUpsideDown = false)
    {
        double scale = height / Height;
        double scaleY = isUpsideDown ? -scale : scale;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"translate({left - Left * scale:0.####} {top - Top * scaleY:0.####}) scale({scale:0.####}{(isUpsideDown ? $" {scaleY:0.####}" : null)})");
    }
}
