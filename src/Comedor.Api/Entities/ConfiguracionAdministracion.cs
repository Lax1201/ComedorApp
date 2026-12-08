namespace Comedor.Api.Entities;

public sealed class ConfiguracionAdministracion
{
    public int Id { get; set; } = 1;

    public string PinHash { get; set; } = string.Empty;

    public string PinSalt { get; set; } = string.Empty;

    public int Iteraciones { get; set; }

    public DateTime FechaActualizacion { get; set; } = DateTime.UtcNow;
}
