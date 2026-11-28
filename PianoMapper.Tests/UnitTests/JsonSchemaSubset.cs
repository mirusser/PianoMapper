using System.Text.Json;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// Checks a JSON value against the JSON-schema subset the AI review request uses (type, enum, required,
/// additionalProperties, properties, items, anyOf, a <c>$ref</c> into <c>$defs</c>, minimum and maximum, and the length
/// and item bounds), so a test can show that an answer following the schema also passes the server's validator. Any
/// other keyword fails the check, so the schema cannot grow beyond what is checked here unnoticed.
/// </summary>
internal static class JsonSchemaSubset
{
    private const string DefinitionPrefix = "#/$defs/";

    internal static bool Accepts(JsonElement schema, JsonElement value) => Accepts(schema, schema, value);

    private static bool Accepts(JsonElement root, JsonElement schema, JsonElement value)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            string name = reference.GetString()!;
            return name.StartsWith(DefinitionPrefix, StringComparison.Ordinal)
                ? Accepts(root, root.GetProperty("$defs").GetProperty(name[DefinitionPrefix.Length..]), value)
                : throw new NotSupportedException($"Unsupported schema reference {name}.");
        }

        if (schema.TryGetProperty("anyOf", out var options))
        {
            return options.EnumerateArray().Any(option => Accepts(root, option, value));
        }

        return schema.EnumerateObject().All(keyword => keyword.Name switch
        {
            "$defs" => true,
            "type" => HasType(value, keyword.Value.GetString()!),
            "enum" => keyword.Value.EnumerateArray().Any(item => JsonElement.DeepEquals(item, value)),
            "minimum" => value.ValueKind != JsonValueKind.Number || value.GetDouble() >= keyword.Value.GetDouble(),
            "maximum" => value.ValueKind != JsonValueKind.Number || value.GetDouble() <= keyword.Value.GetDouble(),
            "minLength" => value.ValueKind != JsonValueKind.String || value.GetString()!.Length >= keyword.Value.GetInt32(),
            "maxLength" => value.ValueKind != JsonValueKind.String || value.GetString()!.Length <= keyword.Value.GetInt32(),
            "minItems" => value.ValueKind != JsonValueKind.Array || value.GetArrayLength() >= keyword.Value.GetInt32(),
            "maxItems" => value.ValueKind != JsonValueKind.Array || value.GetArrayLength() <= keyword.Value.GetInt32(),
            "required" => value.ValueKind != JsonValueKind.Object ||
                keyword.Value.EnumerateArray().All(name => value.TryGetProperty(name.GetString()!, out _)),
            "properties" => value.ValueKind != JsonValueKind.Object || value.EnumerateObject().All(property =>
                !keyword.Value.TryGetProperty(property.Name, out var propertySchema) || Accepts(root, propertySchema, property.Value)),
            "additionalProperties" => value.ValueKind != JsonValueKind.Object || keyword.Value.ValueKind == JsonValueKind.True ||
                value.EnumerateObject().All(property => schema.GetProperty("properties").TryGetProperty(property.Name, out _)),
            "items" => value.ValueKind != JsonValueKind.Array || value.EnumerateArray().All(item => Accepts(root, keyword.Value, item)),
            _ => throw new NotSupportedException($"Unsupported schema keyword {keyword.Name}."),
        });
    }

    private static bool HasType(JsonElement value, string type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => throw new NotSupportedException($"Unsupported schema type {type}."),
    };
}
