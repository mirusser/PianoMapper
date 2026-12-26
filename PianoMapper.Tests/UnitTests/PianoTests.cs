using PianoMapper.Web.Input;
using PianoMapper.Web.Pages;
using PianoMapper.Web.Practice;
using PianoMapper.Web.Rendering;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class PianoTests
{
    [Fact]
    public void GetNotationPerformance_OnlyMatchesTheWrittenScore()
    {
        Score written = RepeatTestScores.Parse("|:m m:| m");
        ScorePerformance performance = ScorePerformance.Create(written, written, 0, 2);
        Score exercise = RepeatTestScores.Parse("m m m");

        Assert.Same(performance, Piano.GetNotationPerformance(written, performance));
        Assert.Null(Piano.GetNotationPerformance(exercise, performance));
        Assert.Null(Piano.GetNotationPerformance(null, performance));
        Assert.Null(Piano.GetNotationPerformance(written, null));
    }

    [Theory]
    [InlineData(true, (int)SightReadingExercisePhase.Inactive, (int)NoteReadingMode.PitchAndRhythm, true)]
    [InlineData(true, (int)SightReadingExercisePhase.Active, (int)NoteReadingMode.PitchAndOrder, true)]
    [InlineData(true, (int)SightReadingExercisePhase.Active, (int)NoteReadingMode.PitchAndRhythm, false)]
    [InlineData(true, (int)SightReadingExercisePhase.Active, (int)NoteReadingMode.PitchAndHold, false)]
    [InlineData(true, (int)SightReadingExercisePhase.Review, (int)NoteReadingMode.PitchAndRhythm, true)]
    [InlineData(false, (int)SightReadingExercisePhase.Inactive, (int)NoteReadingMode.PitchAndRhythm, false)]
    public void CanToggleMetronome_ExercisePhaseAndMode_ReturnsExpectedPolicy(
        bool isAudioInitialized,
        int phaseValue,
        int modeValue,
        bool expected)
    {
        bool canToggle = Piano.CanToggleMetronome(
            isAudioInitialized,
            (SightReadingExercisePhase)phaseValue,
            (NoteReadingMode)modeValue);

        Assert.Equal(expected, canToggle);
    }

    [Fact]
    public void CanToggleMetronome_ScorePlaybackActive_ReturnsFalse()
    {
        bool canToggle = Piano.CanToggleMetronome(
            isAudioInitialized: true,
            phase: SightReadingExercisePhase.Inactive,
            mode: NoteReadingMode.PitchAndRhythm,
            isScorePlaybackActive: true);

        Assert.False(canToggle);
    }

    [Fact]
    public void FormatTimingLabel_CompoundEighthMeter_ShowsTheFeltPulse()
    {
        string label = Piano.FormatTimingLabel(
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(120));

        Assert.Equal("6/8 · 120 eighth-note BPM (40 dotted-quarter pulses)", label);
    }

    [Fact]
    public void FormatTimingLabel_SimpleMeter_RemainsConcise()
    {
        string label = Piano.FormatTimingLabel(
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120));

        Assert.Equal("4/4 · 120 BPM", label);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void ShouldContinueVisualizationRefresh_GrandStaffState_ReturnsExpectedPolicy(
        bool hasLoadedScore,
        bool hasScheduledKeyboardNotes,
        bool expected)
    {
        bool shouldContinue = Piano.ShouldContinueVisualizationRefresh(
            hasLoadedScore,
            hasScheduledKeyboardNotes: hasScheduledKeyboardNotes);

        Assert.Equal(expected, shouldContinue);
    }

    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(null, 2.0, null, true)]
    [InlineData(null, 2.0, 2.0, false)]
    [InlineData(null, 6.0, 2.0, true)]
    [InlineData(2.0, 2.0, 2.0, true)]
    public void ShouldScorePageFollowCursor_State_ReturnsExpectedPolicy(
        double? playbackCursorBeats,
        double? followedCursorBeats,
        double? heldPageCursorBeats,
        bool expected)
    {
        // Paging by hand keeps the page while the note-checking or practice-review cursor stays where it was; the page
        // follows again once that cursor moves on, and playback's own cursor always moves it.
        bool follows = Piano.ShouldScorePageFollowCursor(playbackCursorBeats, followedCursorBeats, heldPageCursorBeats);

        Assert.Equal(expected, follows);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void IsSceneRefreshedByVisualizationTicker_State_ReturnsExpectedPolicy(
        bool isVisualizationTickerRunning,
        bool hasNotationScore,
        bool expected)
    {
        // A key event may leave the live grand staff to the running ticker's next tick: a chord's presses and releases
        // then cost one rebuild instead of one per key. Every other view keeps refreshing at the event.
        bool isRefreshedByTicker = Piano.IsSceneRefreshedByVisualizationTicker(
            isVisualizationTickerRunning,
            hasNotationScore);

        Assert.Equal(expected, isRefreshedByTicker);
    }

    [Theory]
    [InlineData(20, 0, 1, false, false, true)]
    [InlineData(20, 1, -1, false, false, true)]
    [InlineData(20, 0, -1, false, false, false)]
    [InlineData(20, 3, 1, false, false, false)]
    [InlineData(20, 0, 1, true, false, false)]
    [InlineData(20, 0, 1, false, true, false)]
    public void CanChangeScorePage_Request_ReturnsExpectedPolicy(
        int measureCount,
        int activePageIndex,
        int pageDelta,
        bool isScorePlaybackActive,
        bool isPracticeActive,
        bool expected)
    {
        bool canChange = Piano.CanChangeScorePage(
            measureCount,
            activePageIndex,
            pageDelta,
            isScorePlaybackActive,
            isPracticeActive);

        Assert.Equal(expected, canChange);
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(2, 1, false)]
    public void CanChangeScorePage_CustomVisibleMeasureCount_UsesConfiguredPageSize(
        int activePageIndex,
        int pageDelta,
        bool expected)
    {
        bool canChange = Piano.CanChangeScorePage(
            measureCount: 6,
            activePageIndex,
            pageDelta,
            isScorePlaybackActive: false,
            isPracticeActive: false,
            visibleMeasureCount: 2);

        Assert.Equal(expected, canChange);
    }

    [Theory]
    [InlineData(true, true, false, false, true)]
    [InlineData(false, true, false, false, false)]
    [InlineData(true, false, false, false, false)]
    [InlineData(true, true, true, false, false)]
    [InlineData(true, true, false, true, false)]
    public void CanResetScoreHighlights_State_ReturnsExpectedPolicy(
        bool hasScore,
        bool isNoteCheckingEnabled,
        bool isScorePlaybackActive,
        bool isPracticeActive,
        bool expected)
    {
        bool canReset = Piano.CanResetScoreHighlights(
            hasScore,
            isNoteCheckingEnabled,
            isScorePlaybackActive,
            isPracticeActive);

        Assert.Equal(expected, canReset);
    }

    [Fact]
    public void FromPageIndex_RecomputedAfterVisibleMeasureCountChange_KeepsPreviouslyActiveMeasureVisible()
    {
        // Mirrors Piano.SelectVisibleMeasureCountAsync's position-preserving recompute: a user
        // viewing measure 10 (0-indexed) at the old count of 5 changes the count to 3. The new
        // page index is oldFirstMeasure / newVisibleMeasureCount, so the previously active measure
        // stays visible on the newly active row rather than snapping back to page 0.
        const int oldFirstMeasure = 10;
        const int newVisibleMeasureCount = 3;

        var state = ScoreGrandStaffWindowPair.FromPageIndex(
            measureCount: 30,
            oldFirstMeasure / newVisibleMeasureCount,
            newVisibleMeasureCount);

        int activeFirstMeasure = state.ActiveRow == ScoreGrandStaffWindowPair.PhysicalRow.Upper
            ? state.UpperFirstMeasure
            : state.LowerFirstMeasure!.Value;
        Assert.InRange(oldFirstMeasure, activeFirstMeasure, activeFirstMeasure + newVisibleMeasureCount - 1);
    }

    [Theory]
    [InlineData(0, (int)ScoreGrandStaffWindowPair.PhysicalRow.Upper, true)]
    [InlineData(0, (int)ScoreGrandStaffWindowPair.PhysicalRow.Lower, false)]
    [InlineData(1, (int)ScoreGrandStaffWindowPair.PhysicalRow.Upper, false)]
    [InlineData(1, (int)ScoreGrandStaffWindowPair.PhysicalRow.Lower, true)]
    public void GetPerformedNotesForScoreRow_CurrentAndLookAheadRows_ReturnsNotesOnlyForCurrentRow(
        int activePageIndex,
        int renderedRowValue,
        bool expectsNotes)
    {
        var performedNote = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.Zero,
        };
        var windowPair = ScoreGrandStaffWindowPair.FromPageIndex(
            measureCount: 10,
            activePageIndex);

        var result = Piano.GetPerformedNotesForScoreRow(
            [performedNote],
            windowPair,
            (ScoreGrandStaffWindowPair.PhysicalRow)renderedRowValue);

        if (expectsNotes)
        {
            Assert.Same(performedNote, Assert.Single(result));
        }
        else
        {
            Assert.Empty(result);
        }
    }

    [Fact]
    public void ScoreOverlaysEqual_DistinctEquivalentHeldNotes_ReturnsTrue()
    {
        var left = new GrandStaffScoreOverlay(
            null,
            [new GrandStaffNote("C4", 0, 0, 0, IsActive: true)],
            []);
        var right = new GrandStaffScoreOverlay(
            null,
            [new GrandStaffNote("C4", 0, 0, 0, IsActive: true)],
            []);

        Assert.True(Piano.ScoreOverlaysEqual(left, right));
    }

    [Fact]
    public void ScoreOverlaysEqual_DifferentHeldNotes_ReturnsFalse()
    {
        var left = new GrandStaffScoreOverlay(
            null,
            [new GrandStaffNote("C4", 0, 0, 0, IsActive: true)],
            []);
        var right = new GrandStaffScoreOverlay(
            null,
            [new GrandStaffNote("D4", 0, 0, 0, IsActive: true)],
            []);

        Assert.False(Piano.ScoreOverlaysEqual(left, right));
    }

    [Fact]
    public void ScoreOverlaysEqual_PlayedBars_ComparesThemByValue()
    {
        GrandStaffScoreOverlay Overlay(double x1) =>
            new(null, [], []) { PlayedBars = [new GrandStaffPlayedBar(0, x1, 0, HasStart: true, HasEnd: true)] };

        Assert.True(Piano.ScoreOverlaysEqual(Overlay(0.2), Overlay(0.2)));
        Assert.False(Piano.ScoreOverlaysEqual(Overlay(0.2), Overlay(0.3)));
    }

    [Fact]
    public void ScoreOverlaysEqual_WrongKeys_ComparesThemByValue()
    {
        GrandStaffScoreOverlay Overlay(string? accidental) =>
            new(null, [], []) { WrongKeys = [new GrandStaffWrongKey(0.1, 0.2, accidental) { LedgerLineYs = [0.4] }] };

        Assert.True(Piano.ScoreOverlaysEqual(Overlay("♯"), Overlay("♯")));
        Assert.False(Piano.ScoreOverlaysEqual(Overlay("♯"), Overlay(null)));
    }

    [Fact]
    public void ScoreOverlaysEqual_LengthBarFills_ComparesThemByValue()
    {
        GrandStaffScoreOverlay Overlay(double? releasedSeconds) =>
            new(null, [], []) { LengthBarFills = [new GrandStaffLengthBarFill(0, 10, 11, releasedSeconds)] };

        Assert.True(Piano.ScoreOverlaysEqual(Overlay(null), Overlay(null)));
        Assert.False(Piano.ScoreOverlaysEqual(Overlay(null), Overlay(10.5)));
    }

    [Theory]
    [InlineData(false, false, PracticeSessionState.Idle, false)]
    [InlineData(true, false, PracticeSessionState.Idle, true)]
    // Timed practice compares the played bars with the written lengths, so it shows them whatever the box says, from the
    // count-in (so they do not appear, and the page redraw with them, right on beat 1) until the run is restarted or aborted.
    [InlineData(false, false, PracticeSessionState.CountingIn, true)]
    [InlineData(false, false, PracticeSessionState.Running, true)]
    [InlineData(false, false, PracticeSessionState.Finished, true)]
    // They give the rhythm away, so a note-reading exercise shows them only when the learner asks for them, in play-along too.
    [InlineData(true, true, PracticeSessionState.Idle, true)]
    [InlineData(true, true, PracticeSessionState.Running, true)]
    [InlineData(false, true, PracticeSessionState.Idle, false)]
    [InlineData(false, true, PracticeSessionState.Running, false)]
    public void ShowsLengthBars_LearnersChoiceExerciseAndTimedPractice_ForcesThemOnlyInTimedPracticeOfAScore(
        bool areNoteLengthsChosen,
        bool isSightReadingExerciseActive,
        PracticeSessionState practiceState,
        bool expected)
    {
        Assert.Equal(expected, Piano.ShowsLengthBars(areNoteLengthsChosen, isSightReadingExerciseActive, practiceState));
    }

    [Theory]
    [InlineData(true, 64, PracticeSessionState.Finished, false, false, true)]
    // Only a press restarts: not a release, nor the note-on with velocity 0 that some pianos send for one.
    [InlineData(false, 0, PracticeSessionState.Finished, false, false, false)]
    [InlineData(true, 0, PracticeSessionState.Finished, false, false, false)]
    // Before a run finishes the key is played in it, and with no run it is played as usual.
    [InlineData(true, 64, PracticeSessionState.CountingIn, false, false, false)]
    [InlineData(true, 64, PracticeSessionState.Running, false, false, false)]
    [InlineData(true, 64, PracticeSessionState.Idle, false, false, false)]
    // A note-reading exercise's play-along finishes in the same state but has its own retry.
    [InlineData(true, 64, PracticeSessionState.Finished, true, false, false)]
    // The other keys of a chord whose first key started the restart belong to it, whatever state the run is in by then.
    [InlineData(true, 64, PracticeSessionState.CountingIn, false, true, true)]
    [InlineData(false, 0, PracticeSessionState.CountingIn, false, true, false)]
    public void IsPracticeRestartPress_MidiEventAndPracticeState_RestartsOnlyAFinishedTimedRunOfAScore(
        bool isNoteOn,
        int velocity,
        PracticeSessionState practiceState,
        bool isSightReadingExerciseActive,
        bool isRestartingPractice,
        bool expected)
    {
        var midiEvent = new BrowserMidiEvent
        {
            NoteId = "midi:fp-10:0:60",
            MidiNumber = 60,
            Velocity = velocity,
            IsNoteOn = isNoteOn,
        };

        Assert.Equal(
            expected,
            Piano.IsPracticeRestartPress(midiEvent, practiceState, isSightReadingExerciseActive, isRestartingPractice));
    }

    [Theory]
    [InlineData(null, "80", 4, 80)]
    [InlineData("3", null, 3, 100)]
    [InlineData("3", "80", 3, 80)]
    // Clamped as the fields clamp what they commit.
    [InlineData(null, "500", 4, 300)]
    [InlineData("20", null, 12, 100)]
    public void GetTypedTiming_TypedFieldsChangeTheTiming_ReturnsTheTypedTiming(
        string? typedMeterNumeratorText,
        string? typedTempoText,
        int expectedNumerator,
        int expectedBeatsPerMinute)
    {
        var quarter = new NoteValue(4);

        var typedTiming = Piano.GetTypedTiming(
            typedMeterNumeratorText,
            typedTempoText,
            new TimeSignature(4, quarter),
            new Tempo(100));

        Assert.Equal(
            (new TimeSignature(expectedNumerator, quarter), new Tempo(expectedBeatsPerMinute)),
            typedTiming);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("4", "100")]
    // A cleared field commits the timing already in use.
    [InlineData("", "")]
    public void GetTypedTiming_NothingTypedChangesTheTiming_ReturnsNull(string? typedMeterNumeratorText, string? typedTempoText)
    {
        var typedTiming = Piano.GetTypedTiming(
            typedMeterNumeratorText,
            typedTempoText,
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(100));

        Assert.Null(typedTiming);
    }

    [Fact]
    public void ScoreOverlaysEqual_OverlayRebuiltWithWrongAndExtraKeys_StaysEqual()
    {
        var c4 = new Pitch(NoteLetter.C, 0, 4);
        var score = new Score(
            "played bars",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [new ScoreMeasure([new ScoreNote(c4, new NoteValue(1), 0, 0, Staff.Treble)], [])]);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        // A C♯4 graded against the written C4 stands on middle C's ledger line; a C6 nobody wrote, on two above the staff.
        PlayedBarSpan[] spans =
        [
            new(new Pitch(NoteLetter.C, 1, 4), 0, 0, 1, HasStart: true, HasEnd: true, IsHeld: false, score.Measures[0].Notes[0]),
            new(new Pitch(NoteLetter.C, 0, 6), 0, 2, 3, HasStart: true, HasEnd: true, IsHeld: false, WrittenNote: null),
        ];
        GrandStaffScoreOverlay Build() =>
            GrandStaffSceneBuilder.BuildScoreOverlay(parts, score, firstVisibleMeasure: 0, cursorBeats: null, playedBarSpans: spans);

        // The page rebuilds the overlay on every tick; an equal one must be recognised, or every tick redraws the page.
        Assert.True(Piano.ScoreOverlaysEqual(Build(), Build()));
    }

    [Fact]
    public void SeparateLiveGrandStaffCursor_CursorLinePresent_ProjectsCursorAndRemovesItFromScene()
    {
        var scene = new GrandStaffScene(
            [
                new GrandStaffLine(-0.92, -0.5, 0.96, -0.5, GrandStaffLineKind.Staff),
                new GrandStaffLine(-0.37, -0.5, -0.37, 0.5, GrandStaffLineKind.Cursor),
            ],
            [],
            []);
        var timeSignature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(60);

        var (cursorFreeScene, cursor) = Piano.SeparateLiveGrandStaffCursor(
            scene,
            TimeSpan.FromSeconds(5),
            timeSignature,
            tempo,
            startTime: TimeSpan.FromSeconds(12.5));

        Assert.DoesNotContain(cursorFreeScene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(
            new LiveGrandStaffCursorState(60, 4, 0, -0.5, 0.5, AnchorSeconds: 12.5),
            cursor);
    }

    [Fact]
    public void SeparateLiveGrandStaffCursor_NoKeyPressedYet_GivesTheCursorNoAnchorToMoveFrom()
    {
        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair([], TimeSpan.Zero);

        var upperRow = Piano.SeparateLiveGrandStaffCursor(
            upper, TimeSpan.Zero, new TimeSignature(4, new NoteValue(4)), new Tempo(120), startTime: null);
        var lowerRow = Piano.SeparateLiveGrandStaffCursor(
            lower, TimeSpan.Zero, new TimeSignature(4, new NoteValue(4)), new Tempo(120), startTime: null);

        Assert.NotNull(upperRow.Cursor);
        Assert.Null(upperRow.Cursor.AnchorSeconds);
        Assert.Null(lowerRow.Cursor);
    }

    [Fact]
    public void GetMidiStatusMessage_BrowserWithoutWebMidi_ExplainsWhy()
    {
        var status = new BrowserMidiConnectionStatus { IsSupported = false };

        Assert.NotEmpty(Piano.GetMidiStatusMessage(status));
    }

    [Fact]
    public void GetMidiStatusMessage_PermissionRequired_IsEmpty()
    {
        var status = new BrowserMidiConnectionStatus { IsSupported = true, IsPermissionRequired = true };

        Assert.Empty(Piano.GetMidiStatusMessage(status));
    }

    [Fact]
    public void GetMidiStatusMessage_NoPianoFound_IsEmptyBecauseTheConnectionSummaryAlreadySaysSo()
    {
        var status = new BrowserMidiConnectionStatus { IsSupported = true };

        Assert.Empty(Piano.GetMidiStatusMessage(status));
    }

    [Theory]
    [InlineData("FP-10 MIDI 1", null)]
    [InlineData(null, "FP-10 MIDI 1")]
    [InlineData("FP-10 MIDI 1", "FP-10 MIDI 1")]
    public void GetMidiStatusMessage_Connected_IsEmptyBecauseTheConnectionSummaryAlreadyShowsTheDevices(
        string? inputName,
        string? outputName)
    {
        var status = new BrowserMidiConnectionStatus
        {
            IsSupported = true,
            InputNames = inputName is null ? [] : [inputName],
            OutputName = outputName,
        };

        Assert.Empty(Piano.GetMidiStatusMessage(status));
    }
}
