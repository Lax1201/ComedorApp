namespace Comedor.Api.Services;

internal static class BloqueoComedor
{
    public static readonly SemaphoreSlim Comandas = new(1, 1);
}
