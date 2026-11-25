using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cantera.Application.Primitives;

/// <summary>
/// PATCH carries three states per field, not two: absent means "leave it", null means "clear
/// it", and a value means "set it". A nullable alone cannot tell absent from null, and
/// guessing turns "move this unit to the root" into "leave it where it is".
/// </summary>
[JsonConverter(typeof(PatchConverterFactory))]
public readonly struct Patch<T>
{
    internal Patch(T value, bool isSet)
    {
        Value = value;
        IsSet = isSet;
    }

    public T Value { get; }

    public bool IsSet { get; }
}

/// <summary>
/// Reads any JSON value as a set patch. A null token is a set patch carrying <c>null</c>,
/// which is what lets an explicit null clear a parent.
/// </summary>
internal sealed class PatchConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Patch<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        var inner = typeToConvert.GetGenericArguments()[0];
        var converter = typeof(PatchConverter<>).MakeGenericType(inner);
        return (JsonConverter)Activator.CreateInstance(converter)!;
    }
}

internal sealed class PatchConverter<T> : JsonConverter<Patch<T>>
{
    public override Patch<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return new Patch<T>(default!, isSet: true);
        }

        var value = JsonSerializer.Deserialize<T>(ref reader, options);
        return new Patch<T>(value!, isSet: true);
    }

    public override void Write(Utf8JsonWriter writer, Patch<T> value, JsonSerializerOptions options)
    {
        if (!value.IsSet)
        {
            writer.WriteNullValue();
            return;
        }

        JsonSerializer.Serialize(writer, value.Value, options);
    }
}
