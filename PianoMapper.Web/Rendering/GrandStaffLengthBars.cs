using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

internal static class GrandStaffLengthBars
{
    private const double BeatComparisonTolerance = 1e-9;
    private const int SemitonesPerOctave = 12;

    internal static IReadOnlyList<GrandStaffLengthBar> Build(
        Score score,
        ScoreTimingIndex timing,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> layouts,
        int firstMeasure,
        int lastMeasureExclusive,
        Func<ScoreNote, double> getNoteY)
    {
        double windowStart = timing.GetMeasureStartBeats(firstMeasure);
        double windowEnd = timing.GetMeasureStartBeats(lastMeasureExclusive);
        var bars = new List<GrandStaffLengthBar>();
        var previousPressByKey = new Dictionary<int, (double StartBeat, double EndBeat, bool UsesAlternateFill)>();
        foreach (ScoreEvent press in ScoreDerivation.Flatten(score))
        {
            if (press.OnsetBeats >= windowEnd - BeatComparisonTolerance)
            {
                break;
            }

            // Track complete presses before clipping so the shade sequence continues across rows.
            int midiNumber = press.Pitch.MidiNumber;
            double pressEnd = press.OnsetBeats + press.DurationBeats;
            double keyEnd = pressEnd;
            bool usesAlternateFill = false;
            if (previousPressByKey.TryGetValue(midiNumber, out var previous))
            {
                if (Math.Abs(press.OnsetBeats - previous.StartBeat) <= BeatComparisonTolerance)
                {
                    // Simultaneous voices share the attack and keep the key occupied for the longest duration.
                    usesAlternateFill = previous.UsesAlternateFill;
                    keyEnd = Math.Max(pressEnd, previous.EndBeat);
                }
                else
                {
                    usesAlternateFill = Math.Abs(press.OnsetBeats - previous.EndBeat) <= BeatComparisonTolerance &&
                        !previous.UsesAlternateFill;
                }
            }

            previousPressByKey[midiNumber] = (press.OnsetBeats, keyEnd, usesAlternateFill);

            if (pressEnd <= windowStart + BeatComparisonTolerance)
            {
                continue;
            }

            int pitchClass = ((midiNumber % SemitonesPerOctave) + SemitonesPerOctave) % SemitonesPerOctave;
            // The tied notes of a press are one held key: in one measure they make one bar, with no joint between
            // them, and every part of the press sounds from its attack to its release.
            int previousBarIndex = -1;
            int previousMeasure = -1;
            double previousEnd = double.NaN;
            double previousY = double.NaN;
            double noteStart = press.OnsetBeats;
            for (int index = 0; index < press.SourceNotes.Count; index++)
            {
                ScoreNote note = press.SourceNotes[index];
                double noteEnd = noteStart + MusicalTime.GetBeats(note.NoteValue, score.TimeSignature);
                if (noteStart >= windowEnd - BeatComparisonTolerance)
                {
                    break;
                }

                if (noteEnd > windowStart + BeatComparisonTolerance)
                {
                    int startingMeasure = Math.Max(firstMeasure, timing.FindMeasureIndex(noteStart));
                    double y = getNoteY(note);
                    for (int measure = startingMeasure; measure < lastMeasureExclusive; measure++)
                    {
                        double measureStart = timing.GetMeasureStartBeats(measure);
                        double measureEnd = timing.GetMeasureStartBeats(measure + 1);
                        if (measureStart >= noteEnd - BeatComparisonTolerance)
                        {
                            break;
                        }

                        double start = Math.Max(noteStart, measureStart);
                        double end = Math.Min(noteEnd, measureEnd);
                        if (end - start <= BeatComparisonTolerance)
                        {
                            continue;
                        }

                        ScoreNotationMeasureLayout layout = layouts[measure];
                        bool hasEnd = index == press.SourceNotes.Count - 1 && noteEnd - end <= BeatComparisonTolerance;
                        if (measure == previousMeasure &&
                            y == previousY &&
                            Math.Abs(start - previousEnd) <= BeatComparisonTolerance)
                        {
                            bars[previousBarIndex] = bars[previousBarIndex] with
                            {
                                X1 = layout.GetTimeX(end - measureStart),
                                HasEnd = hasEnd,
                                LengthInBeats = bars[previousBarIndex].LengthInBeats + end - start,
                            };
                        }
                        else
                        {
                            bars.Add(new GrandStaffLengthBar(
                                layout.GetTimeX(start - measureStart),
                                layout.GetTimeX(end - measureStart),
                                y,
                                HasStart: index == 0 && start - noteStart <= BeatComparisonTolerance,
                                HasEnd: hasEnd,
                                PitchClass: pitchClass,
                                UsesAlternateFill: usesAlternateFill,
                                ScoreOnsetBeats: press.OnsetBeats,
                                ScoreEndBeats: pressEnd)
                            {
                                FirstNote = note,
                                FirstNoteOffsetBeats = start - noteStart,
                                LengthInBeats = end - start,
                            });
                            previousBarIndex = bars.Count - 1;
                        }

                        previousMeasure = measure;
                        previousEnd = end;
                        previousY = y;
                    }
                }

                noteStart = noteEnd;
            }
        }

        return [.. bars.OrderBy(bar => bar.X0).ThenByDescending(bar => bar.X1)];
    }
}
