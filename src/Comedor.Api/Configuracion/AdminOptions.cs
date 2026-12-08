namespace Comedor.Api.Configuracion;

public sealed class AdminOptions
{
    public const string Seccion = "Admin";

    public string? PinInicial { get; set; }

    public int SesionMinutos { get; set; } = 30;

    public int MaxIntentos { get; set; } = 5;

    public int BloqueoMinutos { get; set; } = 5;

    public void Validar()
    {
        if (SesionMinutos is < 1 or > 240)
        {
            throw new InvalidOperationException("Admin:SesionMinutos debe estar entre 1 y 240.");
        }

        if (MaxIntentos is < 1 or > 20)
        {
            throw new InvalidOperationException("Admin:MaxIntentos debe estar entre 1 y 20.");
        }

        if (BloqueoMinutos is < 1 or > 120)
        {
            throw new InvalidOperationException("Admin:BloqueoMinutos debe estar entre 1 y 120.");
        }

        if (!string.IsNullOrWhiteSpace(PinInicial) && !EsPinValido(PinInicial))
        {
            throw new InvalidOperationException("Admin:PinInicial debe tener entre 4 y 12 dígitos.");
        }
    }

    public static bool EsPinValido(string pin)
    {
        return pin.Length is >= 4 and <= 12 && pin.All(char.IsAsciiDigit);
    }
}
