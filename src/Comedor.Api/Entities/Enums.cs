namespace Comedor.Api.Entities;

public enum TipoPedido
{
    PARA_AQUI,
    PARA_LLEVAR,
}

public enum EstadoPago
{
    SIN_PAGAR,
    A_CREDITO,
    PAGADA,
}

public enum TipoImpresion
{
    ORIGINAL,
    REIMPRESION,
    ADICION,
    REPORTE_DIARIO,
    COMPROBANTE_CREDITO,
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
