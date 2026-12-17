using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class DropdownSelectStateTests
{
    private static readonly DropdownOption[] Modes =
    [
        new("PitchAndOrder", "Pitch only", "self-paced"),
        new("RhythmOnly", "Rhythm only", "tap on any key"),
        new("PitchAndRhythm", "Pitch + rhythm", "on the beat"),
        new("PitchAndHold", "Pitch + hold", "written duration"),
        new("PitchHoldAndRhythm", "Pitch + hold + rhythm", "on the beat, held"),
    ];

    private static readonly DropdownOption[] Measures = Enumerable.Range(1, 20)
        .Select(number => number.ToString(CultureInfo.InvariantCulture))
        .Select(number => new DropdownOption(number, number))
        .ToArray();

    [Theory]
    [InlineData("ArrowDown")]
    [InlineData("ArrowUp")]
    [InlineData("Enter")]
    [InlineData(" ")]
    public void HandleKeyDown_ClosedOpeningKey_OpensOnTheChosenOptionWithoutChoosing(string key)
    {
        var state = new DropdownSelectState();

        int? chosen = state.HandleKeyDown(key, Modes, selectedIndex: 2);

        Assert.Null(chosen);
        Assert.True(state.IsOpen);
        Assert.Equal(2, state.ActiveIndex);
    }

    [Fact]
    public void HandleKeyDown_ClosedWithNothingChosen_OpensOnTheFirstOption()
    {
        var state = new DropdownSelectState();

        state.HandleKeyDown("ArrowDown", Modes, selectedIndex: -1);

        Assert.Equal(0, state.ActiveIndex);
    }

    [Theory]
    [InlineData("Home", 0)]
    [InlineData("End", 4)]
    public void HandleKeyDown_ClosedHomeOrEnd_OpensOnTheFirstOrLastOption(string key, int expectedActive)
    {
        var state = new DropdownSelectState();

        state.HandleKeyDown(key, Modes, selectedIndex: 2);

        Assert.True(state.IsOpen);
        Assert.Equal(expectedActive, state.ActiveIndex);
    }

    [Theory]
    [InlineData("ArrowDown", 2, 3)]
    [InlineData("ArrowDown", 4, 4)]
    [InlineData("ArrowUp", 2, 1)]
    [InlineData("ArrowUp", 0, 0)]
    [InlineData("Home", 3, 0)]
    [InlineData("End", 1, 4)]
    public void HandleKeyDown_OpenMoveKey_MovesTheActiveOptionAndStopsAtTheEnds(string key, int selected, int expectedActive)
    {
        var state = new DropdownSelectState();
        state.Open(Modes, selected);

        int? chosen = state.HandleKeyDown(key, Modes, selected);

        Assert.Null(chosen);
        Assert.True(state.IsOpen);
        Assert.Equal(expectedActive, state.ActiveIndex);
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData(" ")]
    [InlineData("Tab")]
    public void HandleKeyDown_OpenChooseKey_ChoosesTheActiveOptionAndCloses(string key)
    {
        var state = new DropdownSelectState();
        state.Open(Modes, selectedIndex: 0);
        state.HandleKeyDown("ArrowDown", Modes, selectedIndex: 0);
        state.HandleKeyDown("ArrowDown", Modes, selectedIndex: 0);

        int? chosen = state.HandleKeyDown(key, Modes, selectedIndex: 0);

        Assert.Equal(2, chosen);
        Assert.False(state.IsOpen);
    }

    [Fact]
    public void HandleKeyDown_OpenEscape_ClosesWithoutChoosing()
    {
        var state = new DropdownSelectState();
        state.Open(Modes, selectedIndex: 0);
        state.HandleKeyDown("ArrowDown", Modes, selectedIndex: 0);

        int? chosen = state.HandleKeyDown("Escape", Modes, selectedIndex: 0);

        Assert.Null(chosen);
        Assert.False(state.IsOpen);
    }

    [Theory]
    [InlineData("Escape")]
    [InlineData("Tab")]
    [InlineData("Shift")]
    [InlineData("F5")]
    public void HandleKeyDown_ClosedOtherKey_StaysClosed(string key)
    {
        var state = new DropdownSelectState();

        int? chosen = state.HandleKeyDown(key, Modes, selectedIndex: 0);

        Assert.Null(chosen);
        Assert.False(state.IsOpen);
    }

    [Fact]
    public void HandleKeyDown_OpenUnhandledKey_KeepsTheListAsItIs()
    {
        var state = new DropdownSelectState();
        state.Open(Modes, selectedIndex: 1);

        int? chosen = state.HandleKeyDown("Shift", Modes, selectedIndex: 1);

        Assert.Null(chosen);
        Assert.True(state.IsOpen);
        Assert.Equal(1, state.ActiveIndex);
    }

    /// <summary>A letter goes to the next option starting with it, and the same letter again goes on to the one after.</summary>
    [Fact]
    public void HandleKeyDown_SameLetterTyped_CyclesThroughTheOptionsStartingWithIt()
    {
        var time = new FakeTimeProvider();
        var state = new DropdownSelectState(time);
        state.Open(Modes, selectedIndex: 1);

        state.HandleKeyDown("p", Modes, selectedIndex: 1);
        int afterFirst = state.ActiveIndex;
        time.Advance(TimeSpan.FromMilliseconds(100));
        state.HandleKeyDown("p", Modes, selectedIndex: 1);
        int afterSecond = state.ActiveIndex;
        time.Advance(TimeSpan.FromMilliseconds(100));
        state.HandleKeyDown("P", Modes, selectedIndex: 1);

        Assert.Equal([2, 3, 4], [afterFirst, afterSecond, state.ActiveIndex]);
    }

    [Fact]
    public void HandleKeyDown_WordTypedQuickly_FindsTheOptionStartingWithIt()
    {
        var time = new FakeTimeProvider();
        var state = new DropdownSelectState(time);
        state.Open(Measures, selectedIndex: 0);

        state.HandleKeyDown("1", Measures, selectedIndex: 0);
        time.Advance(TimeSpan.FromMilliseconds(200));
        state.HandleKeyDown("2", Measures, selectedIndex: 0);

        Assert.Equal("12", Measures[state.ActiveIndex].Label);
    }

    /// <summary>Typed quickly, "1" then "2" finds 12; after a pause the "2" is a new search, from 10 on to 20.</summary>
    [Fact]
    public void HandleKeyDown_PauseBetweenKeys_StartsANewSearch()
    {
        var time = new FakeTimeProvider();
        var state = new DropdownSelectState(time);
        state.Open(Measures, selectedIndex: 0);

        state.HandleKeyDown("1", Measures, selectedIndex: 0);
        string afterOne = Measures[state.ActiveIndex].Label;
        time.Advance(TimeSpan.FromSeconds(1));
        state.HandleKeyDown("2", Measures, selectedIndex: 0);

        Assert.Equal(("10", "20"), (afterOne, Measures[state.ActiveIndex].Label));
    }

    [Fact]
    public void HandleKeyDown_ClosedLetter_OpensOnTheNextOptionStartingWithIt()
    {
        var state = new DropdownSelectState(new FakeTimeProvider());

        int? chosen = state.HandleKeyDown("r", Modes, selectedIndex: 0);

        Assert.Null(chosen);
        Assert.True(state.IsOpen);
        Assert.Equal("Rhythm only", Modes[state.ActiveIndex].Label);
    }

    [Fact]
    public void HandleKeyDown_LetterNoOptionStartsWith_KeepsTheActiveOption()
    {
        var state = new DropdownSelectState(new FakeTimeProvider());
        state.Open(Modes, selectedIndex: 3);

        state.HandleKeyDown("z", Modes, selectedIndex: 3);

        Assert.Equal(3, state.ActiveIndex);
    }

    [Fact]
    public void Toggle_TwiceFromClosed_OpensOnTheChosenOptionThenCloses()
    {
        var state = new DropdownSelectState();

        state.Toggle(Modes, selectedIndex: 3);
        (bool IsOpen, int Active) opened = (state.IsOpen, state.ActiveIndex);
        state.Toggle(Modes, selectedIndex: 3);

        Assert.Equal((true, 3), opened);
        Assert.False(state.IsOpen);
    }

    [Fact]
    public void HandleKeyDown_NoOptions_OpensWithNothingToChoose()
    {
        var state = new DropdownSelectState();

        state.HandleKeyDown("ArrowDown", [], selectedIndex: -1);
        int? chosen = state.HandleKeyDown("Enter", [], selectedIndex: -1);

        Assert.Null(chosen);
        Assert.Equal(-1, state.ActiveIndex);
    }
}
