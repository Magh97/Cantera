using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cantera.Api.Json;

/// <summary>
/// Money leaves as a string. `numeric(19,4)` does not fit a double without rounding, and a
/// salary that arrives as 24500 instead of 24500.0000 is a salary nobody can audit later
/// (RULES.md: money is numeric(19,4), serialised as a string).
/// </summary>
public sealed class MoneyJsonConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => decimal.Parse(reader.GetString()!, CultureInfo.InvariantCulture),
            JsonTokenType.Number => reader.GetDecimal(),
            _ => throw new JsonException("Money is a string or a number."),
        };

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("0.0000", CultureInfo.InvariantCulture));
}
