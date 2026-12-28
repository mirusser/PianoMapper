using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// A scene on its way to canvas.js. Blazor's own serializer would look up every type in it first, which takes a phone longer
/// than drawing the staff, so the code for it is generated when the app is built.
/// </summary>
[JsonConverter(typeof(CanvasSceneJsonConverter))]
internal sealed record CanvasSceneJson(GrandStaffScene Scene, GrandStaffScene? PreviousScene = null, bool PackLive = false)
{
    internal byte[]? PackedScene { get; } = PackLive && Scene.LiveParts is { } parts
        ? LiveCanvasScenePacket.Pack(parts, PreviousScene?.LiveParts)
        : null;
}

internal sealed class CanvasSceneJsonConverter : JsonConverter<CanvasSceneJson>
{
    public override CanvasSceneJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException("The browser sends no scenes.");

    public override void Write(Utf8JsonWriter writer, CanvasSceneJson value, JsonSerializerOptions options)
    {
        if (value.PackedScene is not null)
        {
            writer.WriteStartObject();
            writer.WriteBoolean("livePacked", true);
            writer.WriteEndObject();
            return;
        }
        JsonTypeInfo<GrandStaffScene> typeInfo = CanvasSceneJsonContext.Default.GrandStaffScene;
        if (value.Scene.LiveParts is not { } parts)
        {
            JsonSerializer.Serialize(writer, value.Scene, typeInfo);
            return;
        }

        IReadOnlyList<GrandStaffScene>? previous = value.PreviousScene?.LiveParts?.Measures;
        writer.WriteStartObject();
        writer.WritePropertyName("liveBase");
        JsonSerializer.Serialize(writer, parts.Base, typeInfo);
        writer.WritePropertyName("liveMeasures");
        writer.WriteStartArray();
        for (int index = 0; index < parts.Measures.Count; index++)
        {
            GrandStaffScene measure = parts.Measures[index];
            if (previous is not null && index < previous.Count && ReferenceEquals(previous[index], measure))
            {
                writer.WriteNullValue();
            }
            else
            {
                JsonSerializer.Serialize(writer, measure, typeInfo);
            }
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, GenerationMode = JsonSourceGenerationMode.Serialization)]
[JsonSerializable(typeof(GrandStaffScene))]
internal sealed partial class CanvasSceneJsonContext : JsonSerializerContext;
