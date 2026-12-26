using PianoMapper.Music;
using PianoMapper.Web.Input;

namespace PianoMapper.Tests.UnitTests;

public sealed class EarlyKeyPressesTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Pitch E4 = new(NoteLetter.E, 0, 4);

    [Fact]
    public void Take_KeysHeldWhileAudioStarts_ReturnsThemOnceInTheOrderPressed()
    {
        var presses = new EarlyKeyPresses();
        presses.Press("pointer:1", C4);
        presses.Press("pointer:2", E4);

        Assert.Equal(
            [new EarlyKeyPress("pointer:1", C4, IsReleased: false), new EarlyKeyPress("pointer:2", E4, IsReleased: false)],
            presses.Take());
        Assert.Empty(presses.Take());
    }

    [Fact]
    public void Release_AudioIsAllowed_KeepsTheTapBecauseLiftingTheFingerIsWhatAllowedIt()
    {
        var presses = new EarlyKeyPresses();
        presses.Press("pointer:1", C4);

        Assert.True(presses.Release("pointer:1", isAudioAllowed: true));

        Assert.Equal([new EarlyKeyPress("pointer:1", C4, IsReleased: true)], presses.Take());
    }

    [Fact]
    public void Release_AudioStaysOff_ForgetsTheKeySoItDoesNotSoundLater()
    {
        var presses = new EarlyKeyPresses();
        presses.Press("pointer:1", C4);

        Assert.True(presses.Release("pointer:1", isAudioAllowed: false));

        Assert.Empty(presses.Take());
    }

    [Fact]
    public void Press_PointerSlidesToAnotherKey_KeepsOnlyTheKeyItIsOn()
    {
        var presses = new EarlyKeyPresses();
        presses.Press("pointer:1", C4);
        presses.Release("pointer:1", isAudioAllowed: true);

        presses.Press("pointer:1", E4);

        Assert.Equal([new EarlyKeyPress("pointer:1", E4, IsReleased: false)], presses.Take());
    }

    [Fact]
    public void Release_KeyPressedOnceAudioRan_IsNotOneOfThese()
    {
        var presses = new EarlyKeyPresses();
        presses.Press("pointer:1", C4);
        presses.Take();

        Assert.False(presses.Release("pointer:1", isAudioAllowed: true));
        Assert.False(presses.Release("pointer:2", isAudioAllowed: true));
    }
}
