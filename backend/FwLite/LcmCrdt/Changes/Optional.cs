using System.Text.Json;
using System.Text.Json.Serialization;

namespace LcmCrdt.Changes;

/// <summary>
/// For a member of a change that can be null on purpose: null is stored as null, and a member that is missing in the JSON stays missing.
/// Put <see cref="JsonIgnoreAttribute"/> with <see cref="JsonIgnoreCondition.WhenWritingDefault"/> on the property, because a converter can't leave it out
/// </summary>
[JsonConverter(typeof(OptionalConverterFactory))]
public readonly record struct Optional<T>(T Value)
{
    public bool IsGiven { get; } = true;

    public T Or(T unchanged) => IsGiven ? Value : unchanged;

    public static implicit operator Optional<T>(T value) => new(value);
}

internal class OptionalConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Optional<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(typeToConvert.GetGenericArguments()))!;

    private class Converter<T> : JsonConverter<Optional<T>>
    {
        public override bool HandleNull => true;

        public override Optional<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            JsonSerializer.Deserialize<T>(ref reader, options)!;

        public override void Write(Utf8JsonWriter writer, Optional<T> value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value.Value, options);
    }
}
