namespace Comedor.Api.Configuracion;

public sealed class HttpsOptions
{
    public const string Seccion = "Https";

    public bool Enabled { get; set; }

    public int Port { get; set; } = 5081;

    public int HttpLocalPort { get; set; } = 5080;

    public string PfxPath { get; set; } = string.Empty;

    public string PfxPassword { get; set; } = string.Empty;

    public void Validar()
    {
        if (!Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(PfxPath))
        {
            throw new InvalidOperationException("Https:PfxPath no puede estar vacío cuando HTTPS está habilitado.");
        }

        if (!File.Exists(PfxPath))
        {
            throw new InvalidOperationException($"No se encontró el certificado PFX en '{PfxPath}'.");
        }

        if (Port is < 1 or > 65535 || HttpLocalPort is < 1 or > 65535)
        {
            throw new InvalidOperationException("Los puertos HTTPS/HTTP local deben ser válidos.");
        }
    }
}
