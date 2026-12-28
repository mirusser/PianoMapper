using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class ImportLineTests
{
    private static readonly TimeSpan UploadTimeLimit = TimeSpan.FromMinutes(2);
    // Longer than the line waits for a silent page, which some tests let pass.
    private static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(5);

    private readonly FakeTimeProvider time = new();
    private readonly FakeLifetime lifetime = new();
    private readonly Channel<Import> turns = Channel.CreateUnbounded<Import>();
    private ImportLine line = null!;

    public ImportLineTests() => CreateLine(perAddress: 4, waiting: 6);

    [Fact]
    public async Task TakeTurnAsync_SeveralImages_ServesOneAtATime()
    {
        var first = Arrive("first");
        var second = Arrive("second");
        Assert.Equal(["first"], await ReadTurnsAsync(1));
        Assert.Equal(0, line.CountAhead(second.Ticket));

        await first.FinishAsync();

        Assert.Equal(["second"], await ReadTurnsAsync(1));
        Assert.Null(line.CountAhead(second.Ticket));
        await second.FinishAsync();
    }

    [Fact]
    public async Task TakeTurnAsync_PdfsAndImages_WaitForTheirOwnKindOnly()
    {
        var pdfs = Enumerable.Range(1, 3).Select(number => Arrive($"PDF {number}", isPdf: true)).ToArray();
        var images = Enumerable.Range(1, 2).Select(number => Arrive($"image {number}")).ToArray();

        Assert.Equal(["PDF 1", "image 1"], await ReadTurnsAsync(2));
        Assert.Equal(1, line.CountAhead(pdfs[2].Ticket));
        Assert.Equal(0, line.CountAhead(images[1].Ticket));

        await images[0].FinishAsync();
        Assert.Equal(["image 2"], await ReadTurnsAsync(1));
        await pdfs[0].FinishAsync();
        Assert.Equal(["PDF 2"], await ReadTurnsAsync(1));
        await images[1].FinishAsync();
        await pdfs[1].FinishAsync();
        await pdfs[2].FinishAsync();
    }

    [Fact]
    public async Task TakeTurnAsync_OneVisitorSendsSeveral_AnotherVisitorIsNext()
    {
        var busy = Enumerable.Range(1, 3).Select(number => Arrive($"busy {number}", "busy")).ToArray();
        var other = Arrive("other");
        Assert.Equal(["busy 1"], await ReadTurnsAsync(1));
        Assert.Equal(0, line.CountAhead(other.Ticket));
        Assert.Equal(1, line.CountAhead(busy[1].Ticket));
        Assert.Equal(2, line.CountAhead(busy[2].Ticket));

        await busy[0].FinishAsync();

        Assert.Equal(["other"], await ReadTurnsAsync(1));
        await other.FinishAsync();
        Assert.Equal(["busy 2"], await ReadTurnsAsync(1));
        await busy[1].FinishAsync();
        Assert.Equal(["busy 3"], await ReadTurnsAsync(1));
        await busy[2].FinishAsync();
    }

    // Its PDFs keep nobody from importing an image, so they don't cost the visitor a place there.
    [Fact]
    public async Task TakeTurnAsync_VisitorWithPdfs_KeepsThePlaceOfAnImage()
    {
        var running = Arrive("running");
        var pdfs = Enumerable.Range(1, 2).Select(number => Arrive($"PDF {number}", "busy", isPdf: true)).ToArray();

        var image = Arrive("image", "busy");
        var later = Arrive("later");

        Assert.Equal(0, line.CountAhead(image.Ticket));
        Assert.Equal(1, line.CountAhead(later.Ticket));
        foreach (var import in new[] { running, image, later, pdfs[0], pdfs[1] })
        {
            await import.FinishAsync();
        }
    }

    [Fact]
    public async Task TakeTurnAsync_OthersKeepArriving_StillServesEveryImportOfABusyVisitor()
    {
        for (int number = 1; number <= 3; number++)
        {
            Arrive($"busy {number}", "busy");
        }

        int served = 0;
        Import next;
        do
        {
            Arrive($"other {served}");
            next = await NextTurnAsync();
            await next.FinishAsync();
            served++;
        }
        while (next.Name != "busy 3" && served < 20);

        // Some that came later went first, but not all.
        Assert.InRange(served, 6, 19);
    }

    [Fact]
    public async Task TakeTurnAsync_FilesStillArriving_TakeNoTurn()
    {
        using var slow = line.Enter(new ImportVisitor("slow 1", null, null), isPdf: false, () => { });
        using var alsoSlow = line.Enter(new ImportVisitor("slow 2", null, null), isPdf: false, () => { });

        var quick = Arrive("quick");

        Assert.Equal(["quick"], await ReadTurnsAsync(1));
        await quick.FinishAsync();
    }

    [Fact]
    public async Task TakeTurnAsync_WorkAfterTheTurn_LetsTheNextOneStart()
    {
        var first = Arrive("first");
        var second = Arrive("second");

        await first.EndTurnAsync();

        Assert.Equal(["first", "second"], await ReadTurnsAsync(2));
        // Still busy with something else, such as the AI review, so the same visitor can't start another one.
        Assert.Throws<ImportRefusedException>(() => line.Enter(first.Visitor, isPdf: false, () => { }));
        await first.FinishAsync();
        await second.FinishAsync();
    }

    [Fact]
    public async Task TakeTurnAsync_CancelledWhileWaiting_LeavesTheLine()
    {
        var first = Arrive("first");
        var second = Arrive("second");
        var third = Arrive("third");

        await second.CancelAsync();

        Assert.Equal(0, line.CountAhead(third.Ticket));
        await first.FinishAsync();
        Assert.Equal(["first", "third"], await ReadTurnsAsync(2));
        await third.FinishAsync();
    }

    [Fact]
    public async Task TakeTurnAsync_FailedConversion_FreesItsTurn()
    {
        using var place = line.Enter(new ImportVisitor("first", null, null), isPdf: false, () => { });
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            place.TakeTurnAsync<int>(_ => throw new InvalidDataException(), CancellationToken.None));

        var second = Arrive("second");

        Assert.Equal(["second"], await ReadTurnsAsync(1));
        await second.FinishAsync();
    }

    [Fact]
    public async Task TakeTurnAsync_LongerThanTheTimeLimit_StopsAndLetsTheNextOneStart()
    {
        var slow = Arrive("slow");
        var next = Arrive("next");
        Assert.Equal(["slow"], await ReadTurnsAsync(1));

        time.Advance(TimeLimit);

        var exception = await Assert.ThrowsAsync<ImportStoppedException>(slow.WaitForTurnToEndAsync);
        Assert.Equal(ImportLimit.Time, exception.Limit);
        Assert.Equal(["next"], await ReadTurnsAsync(1));
        // The time it waited doesn't count.
        time.Advance(TimeLimit - TimeSpan.FromSeconds(1));
        await next.FinishAsync();
    }

    [Fact]
    public async Task ReceiveAsync_LongerThanTheUploadTimeLimit_Stops()
    {
        using var place = line.Enter(new ImportVisitor("first", null, null), isPdf: false, () => { });
        var upload = place.ReceiveAsync(async cancellationToken =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }, CancellationToken.None);

        time.Advance(UploadTimeLimit);

        var exception = await Assert.ThrowsAsync<ImportStoppedException>(() => upload);
        Assert.Equal(ImportLimit.Upload, exception.Limit);
    }

    [Fact]
    public async Task Enter_SecondImportOfABrowser_IsRefusedUntilTheFirstOneIsDone()
    {
        var browser = Guid.NewGuid();
        var first = Arrive("first", "address 1", browser);

        Assert.Throws<ImportRefusedException>(() => line.Enter(new ImportVisitor("address 2", browser, null), isPdf: false, () => { }));

        await first.FinishAsync();
        using var next = line.Enter(new ImportVisitor("address 2", browser, null), isPdf: false, () => { });
    }

    [Fact]
    public async Task Enter_MoreThanAnAddressMayHave_IsRefusedUntilOneIsDone()
    {
        CreateLine(perAddress: 2, waiting: 6);
        var first = Arrive("first", "room");
        var second = Arrive("second", "room");

        Assert.Throws<ImportRefusedException>(() => line.Enter(new ImportVisitor("room", null, null), isPdf: false, () => { }));
        using var elsewhere = line.Enter(new ImportVisitor("another room", null, null), isPdf: false, () => { });

        await first.FinishAsync();
        using var next = line.Enter(new ImportVisitor("room", null, null), isPdf: false, () => { });
        await second.FinishAsync();
    }

    [Fact]
    public async Task Enter_FullLine_IsRefusedUntilOneIsDone()
    {
        CreateLine(perAddress: 4, waiting: 1);
        var first = Arrive("first");
        var second = Arrive("second");

        Assert.Throws<ImportRefusedException>(() => line.Enter(new ImportVisitor("third", null, null), isPdf: false, () => { }));

        await first.FinishAsync();
        using var third = line.Enter(new ImportVisitor("third", null, null), isPdf: false, () => { });
        await second.FinishAsync();
    }

    [Fact]
    public async Task Enter_PdfsFillTheLine_OnlyAnImageThatNeedNotWaitMayJoin()
    {
        CreateLine(perAddress: 4, waiting: 2);
        var pdfs = Enumerable.Range(1, 3).Select(number => Arrive($"PDF {number}", isPdf: true)).ToArray();
        Assert.Throws<ImportRefusedException>(() => line.Enter(new ImportVisitor("another PDF", null, null), isPdf: true, () => { }));

        var image = Arrive("image");

        Assert.Equal(["PDF 1", "image"], await ReadTurnsAsync(2));
        Assert.Throws<ImportRefusedException>(() => line.Enter(new ImportVisitor("another image", null, null), isPdf: false, () => { }));
        await image.FinishAsync();
        foreach (var pdf in pdfs)
        {
            await pdf.FinishAsync();
        }
    }

    [Fact]
    public async Task CountAhead_VisitorWhoStopsAsking_LosesThePlace()
    {
        var silent = Arrive("silent");
        var present = Arrive("present");
        int olderPageLeaves = 0;
        using var olderPage = line.Enter(new ImportVisitor("older page", null, null), isPdf: false, () => olderPageLeaves++);

        for (int i = 0; i < 3; i++)
        {
            time.Advance(ImportLine.MaximumSilence / 2);
            line.CountAhead(present.Ticket);
        }

        Assert.Equal(1, silent.LeaveCount);
        Assert.Equal(0, present.LeaveCount);
        Assert.Equal(0, olderPageLeaves);
        await silent.FinishAsync();
        await present.FinishAsync();
    }

    [Fact]
    public async Task CountAhead_ServerIsStopping_NobodyLosesThePlaceForBeingSilent()
    {
        var import = Arrive("first");
        lifetime.StopApplication();

        time.Advance(2 * ImportLine.MaximumSilence);

        Assert.Equal(0, import.LeaveCount);
        await import.FinishAsync();
    }

    [Fact]
    public async Task Leave_Ticket_EndsThatImportOnly()
    {
        var first = Arrive("first");
        var second = Arrive("second");

        line.Leave(first.Ticket);
        line.Leave(Guid.NewGuid());

        Assert.Equal(1, first.LeaveCount);
        Assert.Equal(0, second.LeaveCount);
        await first.FinishAsync();
        line.Leave(first.Ticket);
        Assert.Equal(1, first.LeaveCount);
        await second.FinishAsync();
    }

    private void CreateLine(int perAddress, int waiting) =>
        line = new ImportLine(new ScoreImportOptions(perAddress, waiting, UploadTimeLimit, TimeLimit, null), time, lifetime);

    /// <summary>An import whose file is there. Its turn lasts until the test ends it.</summary>
    private Import Arrive(string name, string? address = null, Guid? browser = null, bool isPdf = false)
    {
        var import = new Import(name, isPdf, new ImportVisitor(address ?? name, browser ?? Guid.NewGuid(), Guid.NewGuid()));
        import.Begin(line, turns.Writer);
        return import;
    }

    private async Task<Import> NextTurnAsync() => await turns.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

    private async Task<IReadOnlyList<string>> ReadTurnsAsync(int count)
    {
        var names = new List<string>();
        while (names.Count < count)
        {
            names.Add((await NextTurnAsync()).Name);
        }

        return names;
    }

    private sealed class Import(string name, bool isPdf, ImportVisitor visitor)
    {
        private readonly TaskCompletionSource<int> turn = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly CancellationTokenSource cancellation = new();
        private ImportPlace place = null!;
        private Task turnEnded = null!;

        internal string Name { get; } = name;

        internal ImportVisitor Visitor { get; } = visitor;

        internal Guid Ticket { get; } = visitor.Ticket!.Value;

        internal int LeaveCount { get; private set; }

        internal void Begin(ImportLine line, ChannelWriter<Import> turns)
        {
            place = line.Enter(Visitor, isPdf, () => LeaveCount++);
            turnEnded = place.TakeTurnAsync(cancellationToken =>
            {
                Assert.True(turns.TryWrite(this));
                return turn.Task.WaitAsync(cancellationToken);
            }, cancellation.Token);
        }

        internal Task WaitForTurnToEndAsync() => turnEnded;

        internal Task EndTurnAsync()
        {
            turn.TrySetResult(0);
            return turnEnded;
        }

        internal async Task FinishAsync()
        {
            await EndTurnAsync();
            place.Dispose();
        }

        internal async Task CancelAsync()
        {
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => turnEnded);
            place.Dispose();
        }
    }

    private sealed class FakeLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => stopping.Token;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => stopping.Cancel();
    }
}
