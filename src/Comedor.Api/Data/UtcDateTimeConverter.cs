using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Comedor.Api.Data;

/// <summary>Convierte DateTime a TEXT UTC ISO-8601, como pide la especificación.</summary>
public sealed class UtcDateTimeConverter : ValueConverter<DateTime, string>
{
    public UtcDateTimeConverter()
        : base(
            valor => valor.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            texto => DateTime.Parse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime())
    {
    }
}
