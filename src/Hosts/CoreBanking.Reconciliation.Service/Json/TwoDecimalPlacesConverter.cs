using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoreBanking.Reconciliation.Service.Json;

// 5m and 5.00m are equal, but decimal keeps the scale and JSON would show 5 and 5.00.
// Adding 0.00m raises the scale to at least 2 without rounding: every amount leaves the service as 5.00.
internal sealed class TwoDecimalPlacesConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDecimal();

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value + 0.00m);
}
