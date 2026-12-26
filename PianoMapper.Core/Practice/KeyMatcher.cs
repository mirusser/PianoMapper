using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// Pairs the keys pressed in a timed run with the notes they were pressed for. Keys are taken in the order they were pressed,
/// so what a right key was matched to doesn't change when more keys follow, except that a key struck well ahead of its note
/// gives way to one struck on it.
/// </summary>
internal sealed class KeyMatcher
{
    private const int NoMatch = -1;

    private readonly ExpectedNotes expected;
    private readonly IReadOnlyList<PerformedNote> performedNotes;
    private readonly TimeSpan practiceAnchor;
    private readonly GradingOptions options;
    private readonly int[] keysByNote;
    private readonly bool[] isMatched;
    // How far behind the cursor the learner is (ahead when negative): where the last right key was.
    private TimeSpan lag;

    private KeyMatcher(
        ExpectedNotes expected,
        IReadOnlyList<PerformedNote> performedNotes,
        TimeSpan practiceAnchor,
        GradingOptions options)
    {
        this.expected = expected;
        this.performedNotes = performedNotes;
        this.practiceAnchor = practiceAnchor;
        this.options = options;
        keysByNote = new int[expected.Events.Count];
        Array.Fill(keysByNote, NoMatch);
        isMatched = new bool[performedNotes.Count];
    }

    /// <summary>
    /// The key played for each expected note, right or wrong, or null for none; the keys played for grace notes; and the keys
    /// that stand for no note.
    /// </summary>
    internal static (PerformedNote?[] KeysByNote, IReadOnlyList<GradedGraceNote> GraceNotes, IReadOnlyList<PerformedNote> ExtraKeys) Match(
        ExpectedNotes expected,
        IReadOnlyList<PerformedNote> performedNotes,
        TimeSpan practiceAnchor,
        GradingOptions options)
    {
        var matcher = new KeyMatcher(expected, performedNotes, practiceAnchor, options);
        int[] keysInOrder =
            [.. Enumerable.Range(0, performedNotes.Count).OrderBy(index => performedNotes[index].StartTime)];
        matcher.MatchRightKeys(keysInOrder);
        matcher.ShareUnisonKeys();
        IReadOnlyList<GradedGraceNote> graceNotes = matcher.MatchGraceNotes();
        if (!options.IgnorePitch)
        {
            matcher.MatchWrongKeys(keysInOrder);
        }

        // A key tried out before the run starts is no mistake.
        return (
            [.. matcher.keysByNote.Select(key => key == NoMatch ? null : performedNotes[key])],
            graceNotes,
            [.. performedNotes.Where((_, key) => !matcher.isMatched[key] && matcher.GetTime(key) >= -options.OnsetTolerance)]);
    }

    private void MatchRightKeys(int[] keysInOrder)
    {
        var firstOpenNotes = new Dictionary<IReadOnlyList<int>, int>(ReferenceEqualityComparer.Instance);
        foreach (int key in keysInOrder)
        {
            TimeSpan time = GetTime(key);
            IReadOnlyList<int> notes = expected.GetNotes(performedNotes[key].Pitch);
            int first = firstOpenNotes.GetValueOrDefault(notes);
            while (first < notes.Count && expected.HasClosed(notes[first], time))
            {
                first++;
            }

            firstOpenNotes[notes] = first;
            int match = FindNote(notes, first, time);
            if (match == NoMatch || IsForAGraceNote(performedNotes[key].Pitch, time, match))
            {
                continue;
            }

            if (keysByNote[match] != NoMatch)
            {
                isMatched[keysByNote[match]] = false;
            }

            keysByNote[match] = key;
            isMatched[key] = true;
            lag = time - expected.GetOnset(match);
        }
    }

    private int FindNote(IReadOnlyList<int> notes, int first, TimeSpan time)
    {
        int best = NoMatch;
        int struckAhead = NoMatch;
        for (int index = first; index < notes.Count && expected.HasOpened(notes[index], time); index++)
        {
            int note = notes[index];
            if (expected.HasClosed(note, time) || !CanTake(note, time))
            {
                continue;
            }

            if (options.GradeOnset)
            {
                // The earliest one, unless the key is clearly nearer to a later one for a learner who is as far behind as they
                // were: then the earlier one was left out.
                if (best == NoMatch ||
                    IsClearlyNearer(expected.GetDistance(note, time - lag), expected.GetDistance(best, time - lag)))
                {
                    best = note;
                }
            }
            else if (keysByNote[note] == NoMatch)
            {
                // The earliest one without a key, however late or early this one is: a nearer one would make that a mistake.
                return note;
            }
            else if (struckAhead == NoMatch)
            {
                struckAhead = note;
            }
        }

        return best == NoMatch ? struckAhead : best;
    }

    // A grace note's pitch often comes back as a written note soon after: a key nearer to the grace note is left to that. A
    // grace note on its main note's own key gives way to it, as only the main note counts.
    private bool IsForAGraceNote(Pitch pitch, TimeSpan time, int note) =>
        expected.FindGraceNote(pitch, time) is { } graceNote &&
        graceNote.MainOnset != expected.GetOnset(note) &&
        (time - lag - graceNote.Onset).Duration() < expected.GetDistance(note, time - lag);

    private bool CanTake(int note, TimeSpan time)
    {
        TimeSpan onset = expected.GetOnset(note);
        if (keysByNote[note] != NoMatch)
        {
            TimeSpan earlierTime = GetTime(keysByNote[note]);
            // The earlier key may have been for a grace note on the same key.
            return earlierTime < onset &&
                (IsClearlyNearer(expected.GetDistance(note, time), onset - earlierTime) ||
                    (expected.GetDistance(note, time) < onset - earlierTime &&
                        expected.FindGraceNote(expected.Events[note].Pitch, earlierTime)?.MainOnset == onset));
        }

        // One key answers both hands' notes on it, so later the second note doesn't wait for a key of its own.
        return time <= onset + options.OnsetTolerance || FindUnisonKey(note) == NoMatch;
    }

    private static bool IsClearlyNearer(TimeSpan distance, TimeSpan otherDistance) => distance * 2 < otherDistance;

    // Both hands on one key: the piano has one key for the two notes, so one press answers both.
    private void ShareUnisonKeys()
    {
        for (int note = 0; note < keysByNote.Length; note++)
        {
            if (keysByNote[note] == NoMatch)
            {
                keysByNote[note] = FindUnisonKey(note);
            }
        }
    }

    private int FindUnisonKey(int note)
    {
        if (options.IgnorePitch)
        {
            return NoMatch;
        }

        IReadOnlyList<int> entrance = expected.GetEntrance(note);
        for (int index = 0; index < entrance.Count; index++)
        {
            int other = entrance[index];
            if (other != note && keysByNote[other] != NoMatch &&
                expected.Events[other].Pitch.MidiNumber == expected.Events[note].Pitch.MidiNumber)
            {
                return keysByNote[other];
            }
        }

        return NoMatch;
    }

    private IReadOnlyList<GradedGraceNote> MatchGraceNotes()
    {
        var graceNotes = new List<GradedGraceNote>();
        for (int key = 0; key < performedNotes.Count; key++)
        {
            if (!isMatched[key] && expected.FindGraceNote(performedNotes[key].Pitch, GetTime(key)) is { } graceNote)
            {
                graceNotes.Add(new GradedGraceNote(graceNote.Note, performedNotes[key]));
                isMatched[key] = true;
            }
        }

        return graceNotes;
    }

    // Any other key was meant for the notes it is nearest to in time: it stands for the one without a key that is nearest in
    // pitch. When the timing isn't graded, a wrong key may be as far off as a right one.
    private void MatchWrongKeys(int[] keysInOrder)
    {
        foreach (int key in keysInOrder)
        {
            TimeSpan time = GetTime(key);
            if (isMatched[key] || time < -options.OnsetTolerance)
            {
                continue;
            }

            int midiNumber = performedNotes[key].Pitch.MidiNumber;
            int best = NoMatch;
            foreach (int note in expected.FindNearestEntrance(time))
            {
                bool isInReach = options.GradeOnset
                    ? expected.GetDistance(note, time) <= options.OnsetTolerance
                    : expected.HasOpened(note, time) && !expected.HasClosed(note, time);
                if (keysByNote[note] == NoMatch && isInReach &&
                    (best == NoMatch || GetPitchDistance(note, midiNumber) < GetPitchDistance(best, midiNumber)))
                {
                    best = note;
                }
            }

            if (best != NoMatch)
            {
                keysByNote[best] = key;
                isMatched[key] = true;
            }
        }
    }

    private int GetPitchDistance(int note, int midiNumber) =>
        Math.Abs(expected.Events[note].Pitch.MidiNumber - midiNumber);

    private TimeSpan GetTime(int key) => performedNotes[key].StartTime - practiceAnchor;
}
