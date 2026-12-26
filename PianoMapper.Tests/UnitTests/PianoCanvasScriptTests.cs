using Microsoft.JSInterop;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PianoCanvasScriptTests
{
    [Fact]
    public async Task GetAsync_AfterPreload_HasTheScriptAtOnce()
    {
        var js = new ImportRuntime();
        var script = new PianoCanvasScript(js);
        await script.PreloadAsync();

        ValueTask<IJSObjectReference> module = script.GetAsync();

        Assert.True(module.IsCompletedSuccessfully);
        Assert.Same(js, await module);
        Assert.Equal(["./js/canvas.js"], js.Imports);
    }

    /// <summary>The app starts without the script, and the canvas asks for it again, which reports the failure.</summary>
    [Fact]
    public async Task PreloadAsync_ScriptDoesNotLoad_LeavesItToTheNextRequest()
    {
        var js = new ImportRuntime { Fails = true };
        var script = new PianoCanvasScript(js);
        await script.PreloadAsync();
        await Assert.ThrowsAsync<JSException>(async () => await script.GetAsync());
        js.Fails = false;

        Assert.Same(js, await script.GetAsync());
    }

    private sealed class ImportRuntime : IJSRuntime, IJSObjectReference
    {
        public bool Fails { get; set; }

        public List<string> Imports { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Imports.Add((string)args![0]!);
            return Fails
                ? throw new JSException("The server cannot be reached.")
                : ValueTask.FromResult((TValue)(object)this);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
