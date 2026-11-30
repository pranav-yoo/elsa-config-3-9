using System.Text.Json;
using System.Text.Json.Serialization;

namespace IlWorkflow.API.Json;

/// <summary>
/// Enums travel as their names ("RoundRobin"). Instead of failing the whole body on an unknown name or a number,
/// the value is read as an undefined enum value, so FluentValidation reports it with the list of allowed names
/// ("policy must be one of: Bucket, Specific, RoundRobin, BestAvailable."). Names are matched ignoring case.
/// </summary>
public sealed class EnumNameConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(EnumNameConverter<>).MakeGenericType(typeToConvert))!;

    private sealed class EnumNameConverter<T> : JsonConverter<T> where T : struct, Enum
    {
        // -1 is not a defined value of any of our enums, so validators' Enum.IsDefined rejects it.
        private static readonly T Unknown = (T)Enum.ToObject(typeof(T), -1);

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out var value)
                && Enum.IsDefined(value) && !int.TryParse(reader.GetString(), out _))
                return value;
            reader.Skip();
            return Unknown;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }
}
