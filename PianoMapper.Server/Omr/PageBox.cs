namespace PianoMapper.Server.Omr;

/// <summary>A place on a page, in the pixels Audiveris read it at; Y grows downwards.</summary>
internal readonly record struct PageBox(double Left, double Top, double Width, double Height)
{
    internal double Right => Left + Width;

    internal double Bottom => Top + Height;

    internal double CenterX => Left + (Width / 2);

    internal double CenterY => Top + (Height / 2);
}
