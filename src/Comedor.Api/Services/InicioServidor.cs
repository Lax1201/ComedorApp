namespace Comedor.Api.Services;

public sealed class InicioServidor
{
    public DateTimeOffset IniciadoEn { get; } = DateTimeOffset.Now;

    public TimeSpan Uptime => DateTimeOffset.Now - IniciadoEn;
}
