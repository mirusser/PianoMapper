using System.Text.Json;
using System.Text.Json.Serialization;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// A scene on its way to canvas.js. Blazor's own serializer would look up every type in it first, which takes a phone longer
/// than drawing the staff, so the code for it is generated when the app is built.
/// </summary>
[JsonConverter(typeof(CanvasSceneJsonConverter))]
internal sealed record CanvasSceneJson(GrandStaffScene Scene);

internal sealed class CanvasSceneJsonConverter : JsonConverter<CanvasSceneJson>
{
    public override CanvasSceneJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException("The browser sends no scenes.");

    public override void Write(Utf8JsonWriter writer, CanvasSceneJson value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.Scene, CanvasSceneJsonContext.Default.GrandStaffScene);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, GenerationMode = JsonSourceGenerationMode.Serialization)]
[JsonSerializable(typeof(GrandStaffScene))]
internal sealed partial class CanvasSceneJsonContext : JsonSerializerContext;
