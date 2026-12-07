namespace Comedor.Printing;

/// <summary>
/// Resultado de entregar un documento al transporte.
/// Éxito significa que el transporte aceptó los bytes; no significa que se hayan impreso.
/// </summary>
public sealed record TransportSubmitResult
{
    public bool Exito { get; init; }

    public string? IdTransporte { get; init; }

    public string Mensaje { get; init; } = string.Empty;

    /// <summary>
    /// Indica que el fallo ocurrió antes de crear el trabajo en el spooler,
    /// por lo que es seguro reintentar el envío.
    /// </summary>
    public bool FalloAntesDeCrearElTrabajo { get; init; }

    public bool PuedeReintentarse => !Exito && FalloAntesDeCrearElTrabajo;

    public static TransportSubmitResult Exitoso(string idTransporte, string mensaje = "El trabajo fue aceptado por el transporte.")
    {
        return new TransportSubmitResult
        {
            Exito = true,
            IdTransporte = idTransporte,
            Mensaje = mensaje,
        };
    }

    public static TransportSubmitResult FalloAntesDeCrear(string mensaje)
    {
        return new TransportSubmitResult
        {
            Exito = false,
            Mensaje = mensaje,
            FalloAntesDeCrearElTrabajo = true,
        };
    }

    public static TransportSubmitResult FalloTrasCrear(string? idTransporte, string mensaje)
    {
        return new TransportSubmitResult
        {
            Exito = false,
            IdTransporte = idTransporte,
            Mensaje = mensaje,
            FalloAntesDeCrearElTrabajo = false,
        };
    }
}
