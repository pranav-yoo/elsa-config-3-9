using System.Text.Json;
using System.Text.Json.Serialization;
namespace ILWorkFlow.Infrastructure.Common;

public static class ConfigurationJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new StoredAttributeTypeConverter(), new JsonStringEnumConverter(allowIntegerValues: false) }
    };
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new ArgumentException("A JSON object is required.");

    /// <summary>Setups saved before workflow attributes came from the attribute configuration may hold the retired type
    /// "Choice" (with a "choices" list, which reading skips): it reads as String, the type a Dropdown gets now.</summary>
    private sealed class StoredAttributeTypeConverter : JsonConverter<AttributeType>
    {
        public override AttributeType Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var name = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            if (string.Equals(name, "Choice", StringComparison.OrdinalIgnoreCase)) return AttributeType.String;
            return Enum.TryParse<AttributeType>(name, ignoreCase: true, out var type) && Enum.IsDefined(type)
                ? type : throw new JsonException($"Unknown attribute type '{name}'.");
        }

        public override void Write(Utf8JsonWriter writer, AttributeType value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }
}
