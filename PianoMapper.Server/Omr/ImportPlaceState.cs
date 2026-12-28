namespace PianoMapper.Server.Omr;

internal enum ImportPlaceState
{
    /// <summary>The file is still on its way.</summary>
    Arriving,
    Waiting,
    Running,

    /// <summary>The recognizer is done with it. An AI import goes on without a turn.</summary>
    TurnEnded,
}
