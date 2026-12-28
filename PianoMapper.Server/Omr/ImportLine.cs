namespace PianoMapper.Server.Omr;

/// <summary>
/// The line for the recognizers. One PDF and one image run at a time and the others wait, each for its own kind only: a PDF
/// can take minutes, and reading two at once takes more memory than a small server has. An address with several imports lets
/// the others go first, and nobody can take more places than <see cref="ScoreImportOptions"/> allows.
/// </summary>
internal sealed class ImportLine(ScoreImportOptions options, TimeProvider time, IHostApplicationLifetime lifetime)
{
    /// <summary>
    /// A page asks for its place every few seconds. One that has been silent for this long is gone, even when a proxy still
    /// holds its connection open. Browsers slow the timers of a hidden page down to once a minute.
    /// </summary>
    internal static readonly TimeSpan MaximumSilence = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Another import from the same address joins as if it had come this many turns later. Whoever comes in the meantime
    /// goes first, but it still gets its turn when others keep coming.
    /// </summary>
    private const int TurnsBetweenImportsOfOneAddress = 4;

    private readonly Lock gate = new();
    private readonly List<ImportPlace> places = [];
    private readonly ImportLane pdfs = new();
    private readonly ImportLane images = new();
    private long arrivalCount;

    /// <summary>Takes a place for an import whose file is still to come.</summary>
    /// <param name="leave">Ends the import's request, when the visitor leaves the line or is gone.</param>
    /// <exception cref="ImportRefusedException">A limit is reached.</exception>
    internal ImportPlace Enter(ImportVisitor visitor, bool isPdf, Action leave)
    {
        var lane = isPdf ? pdfs : images;
        lock (gate)
        {
            if (visitor.Browser is not null && places.Any(place => place.Visitor.Browser == visitor.Browser))
            {
                throw new ImportRefusedException("This browser is already importing a score. Wait until that import is done, or cancel it.");
            }

            if (places.Count(place => place.Visitor.Address == visitor.Address) >= options.PerAddress)
            {
                throw new ImportRefusedException("Too many imports from your internet address are running or waiting. Try again when one is done.");
            }

            // PDFs that wait take no place from an image whose turn is free, nor the other way round.
            var turnsToCome = places.Where(place => place.State != ImportPlaceState.TurnEnded).ToLookup(place => place.Lane);
            if (turnsToCome.Contains(lane) && turnsToCome.Sum(others => others.Count() - 1) >= options.Waiting)
            {
                throw new ImportRefusedException("Too many people are waiting for an import. Try again in a few minutes.");
            }

            var place = new ImportPlace(this, visitor, lane, leave);
            places.Add(place);
            if (visitor.Ticket is not null)
            {
                place.Silence = time.CreateTimer(_ => LeaveSilently(place), null, MaximumSilence, Timeout.InfiniteTimeSpan);
            }

            return place;
        }
    }

    /// <summary>How many imports have their turn before this one, or null when it isn't waiting.</summary>
    internal int? CountAhead(Guid ticket)
    {
        lock (gate)
        {
            if (Find(ticket) is not { } place)
            {
                return null;
            }

            place.Silence?.Change(MaximumSilence, Timeout.InfiniteTimeSpan);
            return place.State == ImportPlaceState.Waiting
                ? places.Count(other => other.Lane == place.Lane && other.State == ImportPlaceState.Waiting &&
                    other.Order.CompareTo(place.Order) < 0)
                : null;
        }
    }

    internal void Leave(Guid ticket)
    {
        lock (gate)
        {
            Find(ticket)?.Leave();
        }
    }

    /// <summary>The file has arrived.</summary>
    internal void Join(ImportPlace place)
    {
        lock (gate)
        {
            long turn = places
                .Where(other => other.Lane == place.Lane && other.Visitor.Address == place.Visitor.Address &&
                    other.State is ImportPlaceState.Waiting or ImportPlaceState.Running)
                .Select(other => other.Order.Turn + TurnsBetweenImportsOfOneAddress)
                .Append(place.Lane.TurnCount)
                .Max();
            place.Order = (turn, arrivalCount++);
            place.State = ImportPlaceState.Waiting;
            StartNext(place.Lane);
        }
    }

    internal void EndTurn(ImportPlace place)
    {
        lock (gate)
        {
            place.State = ImportPlaceState.TurnEnded;
            StartNext(place.Lane);
        }
    }

    internal void Remove(ImportPlace place)
    {
        lock (gate)
        {
            place.Silence?.Dispose();
            places.Remove(place);
        }
    }

    /// <summary>Ends <paramref name="work"/> when the time for that part of an import is up.</summary>
    internal async Task<T> RunWithinAsync<T>(
        ImportLimit limit, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        using var timeUp = new CancellationTokenSource(limit == ImportLimit.Upload ? options.UploadTimeLimit : options.TimeLimit, time);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(timeUp.Token, cancellationToken);
        try
        {
            return await work(end.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (timeUp.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new ImportStoppedException(limit, exception);
        }
    }

    // The lock keeps the request alive until it is told to end: it removes its place first.
    private void LeaveSilently(ImportPlace place)
    {
        lock (gate)
        {
            // A server that stops takes no more questions, but still finishes its imports.
            if (places.Contains(place) && !lifetime.ApplicationStopping.IsCancellationRequested)
            {
                place.Leave();
            }
        }
    }

    private ImportPlace? Find(Guid ticket) => places.Find(place => place.Visitor.Ticket == ticket);

    private void StartNext(ImportLane lane)
    {
        var inLane = places.Where(place => place.Lane == lane);
        if (!inLane.Any(place => place.State == ImportPlaceState.Running) &&
            inLane.Where(place => place.State == ImportPlaceState.Waiting).MinBy(place => place.Order) is { } next)
        {
            next.State = ImportPlaceState.Running;
            lane.TurnCount++;
            next.Turn.TrySetResult();
        }
    }
}
