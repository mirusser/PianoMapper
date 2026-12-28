using System.Runtime.CompilerServices;
using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>Engraves only the measures whose input or held-note boundary has changed.</summary>
internal sealed class LiveGrandStaffMeasureCache
{
    private readonly Dictionary<int, Entry> entries = [];
    private readonly Dictionary<int, RowEntry> rows = [];
    private static readonly ConditionalWeakTable<GrandStaffScene, FittedMeasure> fittedMeasures = new();
    private List<PerformedNote>[] visibleSlices = [];
    private int firstVisibleMeasure;

    internal void PrepareRows(IReadOnlyList<PerformedNote> notes, TimeSpan currentTime, TimeSignature signature,
        Tempo tempo, int upperFirstMeasure, int lowerFirstMeasure, TimeSpan? origin)
    {
        int first = Math.Min(upperFirstMeasure, lowerFirstMeasure);
        int end = Math.Max(upperFirstMeasure, lowerFirstMeasure) + GrandStaffLayout.DefaultVisibleMeasureCount;
        foreach (int index in entries.Keys.Where(index => index < first || index >= end).ToArray())
        {
            entries.Remove(index);
        }
        foreach (int index in rows.Keys.Where(index => index != upperFirstMeasure && index != lowerFirstMeasure).ToArray())
        {
            rows.Remove(index);
        }

        // The two visible rows share this partition. Keep the actual input press identity;
        // shift timestamps only for the measures that require engraving.
        firstVisibleMeasure = first;
        TimeSpan rowOrigin = origin ?? TimeSpan.Zero;
        visibleSlices = new List<PerformedNote>[end - first];
        for (int index = 0; index < visibleSlices.Length; index++)
        {
            visibleSlices[index] = [];
        }
        foreach (PerformedNote note in notes)
        {
            if (origin.HasValue && note.StartTime < rowOrigin)
            {
                continue;
            }
            int start = GrandStaffLayout.GetLiveCurrentMeasure(note.StartTime - rowOrigin, signature, tempo);
            int last = Math.Max(start, GrandStaffLayout.GetLiveCurrentMeasure(
                note.ReleaseTime is { } release ? release - rowOrigin : currentTime, signature, tempo));
            for (int index = Math.Max(start, first); index <= Math.Min(last, end - 1); index++)
            {
                visibleSlices[index - first].Add(note);
            }
        }
    }

    internal GrandStaffScene BuildRow(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        TimeSignature signature,
        Tempo tempo,
        int firstMeasure,
        bool showLabels,
        bool simpleLabels,
        GrandStaffScene rowBase,
        TimeSpan origin)
    {
        int count = GrandStaffLayout.DefaultVisibleMeasureCount;
        double currentBeat = MusicalTime.DurationToBeats(currentTime, tempo);
        TimeSpan audioTime = origin + currentTime;
        var measures = new (LiveGrandStaffMeasure Measure, IReadOnlyList<PerformedNote> Notes)[count];
        for (int index = 0; index < count; index++)
        {
            int measure = firstMeasure + index;
            List<PerformedNote> slice = visibleSlices[measure - firstVisibleMeasure];
            // A held segment is stable once the clock is inside its measure, and again once it
            // has continued past the ending barline. Exact boundaries are distinct from either.
            double startBeat = (double)measure * signature.Numerator;
            double endBeat = startBeat + signature.Numerator;
            TimeSpan endTime = origin + MusicalTime.BeatsToDuration(endBeat, tempo);
            bool hasGrowingHead = audioTime <= endTime && slice.Any(note => note.ReleaseTime is null);
            int clockPhase = !hasGrowingHead ? 0 :
                currentBeat <= startBeat ? 1 : currentBeat < endBeat ? 2 : currentBeat == endBeat ? 3 : 4;
            if (!entries.TryGetValue(measure, out Entry? entry) ||
                !entry.Matches(slice, audioTime, endTime, firstMeasure, signature, tempo, showLabels, simpleLabels, clockPhase, origin))
            {
                LiveGrandStaffHeadCache headCache = entry is not null &&
                    entry.MatchesGeometry(firstMeasure, signature, tempo, showLabels, simpleLabels, origin)
                    ? entry.HeadCache : new LiveGrandStaffHeadCache(endTime);
                LiveGrandStaffMeasure part = GrandStaffSceneBuilder.BuildLiveMeasure(slice, currentTime, signature, tempo,
                    firstMeasure, showLabels, growsActiveNotesInBrowser: true, simpleLabels, onlyMeasure: measure,
                    origin: origin, headCache: headCache, clockPhase: clockPhase);
                entry = new Entry(slice.Select(note => Stamp(note, audioTime, endTime)).ToArray(),
                    firstMeasure, signature, tempo, showLabels, simpleLabels, clockPhase, origin, part, headCache);
                entries[measure] = entry;
            }
            measures[index] = (entry.Part, slice);
        }

        LiveGrandStaffMeasure[] parts = measures.Select(item => item.Measure).ToArray();
        // A release can change the color of a tie in the preceding row without changing its
        // cached noteheads. Track that state so a completely settled row can be reused safely.
        var activeTies = new List<bool>();
        foreach (var (measure, measureNotes) in measures)
        {
            foreach (LiveGrandStaffTieHead head in measure.TiedHeads)
            {
                activeTies.Add(measureNotes[head.InputIndex].ReleaseTime is null);
            }
        }
        if (rows.TryGetValue(firstMeasure, out RowEntry? row) &&
            row.Measures.SequenceEqual(parts, ReferenceEqualityComparer.Instance) &&
            row.ActiveTies.SequenceEqual(activeTies) &&
            row.Scene.Lines.SequenceEqual(rowBase.Lines) && row.Scene.Glyphs.SequenceEqual(rowBase.Glyphs))
        {
            return row.Scene;
        }

        GrandStaffScene[] scenes = parts.Select(part => part.Scene).ToArray();
        rowBase = rowBase with
        {
            Ties = GrandStaffSceneBuilder.BuildLiveTies(measures, notes),
            Bands = scenes.SelectMany(scene => scene.Bands).Distinct().OrderByDescending(band => band.Y0).ToArray(),
        };
        // FitLiveRows fits and composes the fragments. Do not flatten the raw notation first.
        GrandStaffScene result = rowBase with { LiveParts = new LiveGrandStaffRowParts(rowBase, scenes) };
        rows[firstMeasure] = new RowEntry(parts, activeTies, result);
        return result;
    }

    // Once a press continues past this measure, the head's value and direction no longer
    // depend on its actual release time. The row still updates the tie's active color.
    private static (Pitch Pitch, TimeSpan StartTime, TimeSpan? ReleaseTime) Stamp(
        PerformedNote note, TimeSpan currentTime, TimeSpan measureEnd) =>
        (note.Pitch, note.StartTime, (note.ReleaseTime ?? currentTime) > measureEnd ? TimeSpan.MaxValue : note.ReleaseTime);

    internal static GrandStaffScene FitMeasure(GrandStaffScene measure, GrandStaffVerticalFit fit,
        Func<GrandStaffScene, GrandStaffVerticalFit, GrandStaffScene> build)
    {
        FittedMeasure cached = fittedMeasures.GetValue(measure, static _ => new FittedMeasure());
        if (cached.Scene is null || cached.Scale != fit.Scale || cached.Offset != fit.Offset)
        {
            cached.Scale = fit.Scale;
            cached.Offset = fit.Offset;
            cached.Scene = build(measure, fit);
        }
        return cached.Scene;
    }

    private sealed class FittedMeasure
    {
        internal double Scale { get; set; }
        internal double Offset { get; set; }
        internal GrandStaffScene? Scene { get; set; }
    }

    private sealed record RowEntry(IReadOnlyList<LiveGrandStaffMeasure> Measures, IReadOnlyList<bool> ActiveTies, GrandStaffScene Scene);

    private sealed class Entry(
        (Pitch Pitch, TimeSpan StartTime, TimeSpan? ReleaseTime)[] notes,
        int firstMeasure,
        TimeSignature signature,
        Tempo tempo,
        bool showLabels,
        bool simpleLabels,
        int clockPhase,
        TimeSpan origin,
        LiveGrandStaffMeasure part,
        LiveGrandStaffHeadCache headCache)
    {
        internal LiveGrandStaffMeasure Part { get; } = part;
        internal LiveGrandStaffHeadCache HeadCache { get; } = headCache;

        internal bool MatchesGeometry(int rowFirstMeasure, TimeSignature meter, Tempo otherTempo, bool labels,
            bool simple, TimeSpan otherOrigin) => firstMeasure == rowFirstMeasure && signature == meter && tempo == otherTempo &&
            showLabels == labels && simpleLabels == simple && origin == otherOrigin;

        internal bool Matches(IReadOnlyList<PerformedNote> other, TimeSpan currentTime, TimeSpan measureEnd,
            int rowFirstMeasure, TimeSignature meter,
            Tempo otherTempo, bool labels, bool simple, int phase, TimeSpan otherOrigin)
        {
            if (!MatchesGeometry(rowFirstMeasure, meter, otherTempo, labels, simple, otherOrigin) ||
                clockPhase != phase || notes.Length != other.Count)
            {
                return false;
            }

            for (int index = 0; index < notes.Length; index++)
            {
                if (notes[index] != Stamp(other[index], currentTime, measureEnd))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
