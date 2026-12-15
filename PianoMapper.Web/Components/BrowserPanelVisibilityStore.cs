using System.Text;
using System.Text.Json;
using Microsoft.JSInterop;

namespace PianoMapper.Web.Components;

/// <summary>
/// Remembers which panels the page shows, in browser local storage, as one JSON object of panel name to shown. It
/// reads synchronously so the page can load the choice before its first render and a hidden panel never flashes up.
/// A storage failure never throws out of this type: loading falls back to the new-page defaults, saving does nothing,
/// and a missing or unreadable panel keeps its default.
/// </summary>
internal sealed class BrowserPanelVisibilityStore(IJSRuntime jsRuntime)
{
    private const string StorageKey = "pianomapper-panel-visibility-v1";
    private const string GetItemFunction = "localStorage.getItem";
    private const string SetItemFunction = "localStorage.setItem";

    internal PagePanelVisibility Load()
    {
        var visibility = new PagePanelVisibility();
        string? json = Read();
        if (string.IsNullOrWhiteSpace(json))
        {
            return visibility;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return visibility;
            }

            foreach (PagePanel panel in Enum.GetValues<PagePanel>())
            {
                if (document.RootElement.TryGetProperty(panel.ToString(), out JsonElement value) &&
                    value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    visibility.SetVisible(panel, value.GetBoolean());
                }
            }
        }
        catch (JsonException)
        {
            return new PagePanelVisibility();
        }

        return visibility;
    }

    internal void Save(PagePanelVisibility visibility)
    {
        ArgumentNullException.ThrowIfNull(visibility);
        if (jsRuntime is not IJSInProcessRuntime inProcessRuntime)
        {
            return;
        }

        try
        {
            inProcessRuntime.InvokeVoid(SetItemFunction, StorageKey, Serialize(visibility));
        }
        catch (JSException)
        {
            // Storage is disabled or full: the choice holds for this visit only.
        }
    }

    private string? Read()
    {
        if (jsRuntime is not IJSInProcessRuntime inProcessRuntime)
        {
            return null;
        }

        try
        {
            return inProcessRuntime.Invoke<string?>(GetItemFunction, StorageKey);
        }
        catch (JSException)
        {
            return null;
        }
    }

    private static string Serialize(PagePanelVisibility visibility)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (PagePanel panel in Enum.GetValues<PagePanel>())
            {
                writer.WriteBoolean(panel.ToString(), visibility.IsVisible(panel));
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
