namespace Comedor.Api.Entities;

public enum TipoPedido
{
    PARA_AQUI,
    PARA_LLEVAR,
}

public enum EstadoPago
{
    SIN_PAGAR,
    PAGADA,
}

public enum TipoImpresion
{
    ORIGINAL,
    REIMPRESION,
    ADICION,
    REPORTE_DIARIO,
}

public enum EstadoImpresion
{
    PENDIENTE,
    EN_PROCESO,
    ENVIADO,
    VERIFICADO,
    ERROR,
    RESULTADO_INCIERTO,
}
