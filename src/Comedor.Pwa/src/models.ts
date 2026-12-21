export type TipoPedido = 'PARA_AQUI' | 'PARA_LLEVAR';
export type EstadoPago = 'SIN_PAGAR' | 'A_CREDITO' | 'PAGADA';
export type EstadoImpresion =
  | 'PENDIENTE'
  | 'EN_PROCESO'
  | 'ENVIADO'
  | 'VERIFICADO'
  | 'ERROR'
  | 'RESULTADO_INCIERTO';

export interface SaludGeneral {
  ok: boolean;
  version: string;
  hora: string;
  fechaOperativa: string;
  tienda: string;
}

export interface Categoria {
  id: number;
  nombre: string;
  orden: number;
  activa: boolean;
}

export interface Producto {
  id: number;
  categoriaId: number;
  categoriaNombre: string;
  nombre: string;
  unidad: string;
  precioCentavos: number;
  activo: boolean;
  orden: number;
  opcionesPreparacion: string[];
  imagenUrl?: string | null;
}

export interface ComponentePlantilla {
  productoId: number;
  nombreProducto: string;
  precioCentavos: number;
  cantidad: number;
}

export interface Plantilla {
  id: number;
  nombre: string;
  activa: boolean;
  orden: number;
  precioTotalCentavos: number;
  componentes: ComponentePlantilla[];
}

export interface LineaCarrito {
  productoId: number;
  nombre: string;
  precioCentavos: number;
  cantidad: number;
  observaciones: string;
}

export interface Borrador {
  tipo: TipoPedido;
  nombreCliente: string;
  lineas: LineaCarrito[];
  observacionesGenerales: string;
  cantidadPlatos: number;
  claveIdempotencia: string;
  actualizadoEn: string;
  clienteCreditoId?: number | null;
}

export interface ClienteCredito {
  id: number;
  nombre: string;
  nota: string | null;
  activo: boolean;
  fechaCreacion: string;
  saldoPendienteCentavos: number;
  ordenesPendientes: number;
  ultimaActividad: string | null;
}

export interface ComandaCredito {
  id: string;
  fechaOperativa: string;
  numeroDiario: number;
  tipoPedido: TipoPedido;
  estadoPago: EstadoPago;
  totalCentavos: number;
  fechaCreacion: string;
  fechaPago: string | null;
  cantidadPlatos: number;
}

export interface AbonoCredito {
  id: string;
  clienteCreditoId: number;
  montoCentavos: number;
  nota: string | null;
  fechaCreacion: string;
  fechaOperativa: string;
  anulado: boolean;
  fechaAnulacion: string | null;
  motivoAnulacion: string | null;
}

export interface ClienteCreditoDetalle {
  cliente: ClienteCredito;
  totalCargosCentavos: number;
  totalAbonosVigentesCentavos: number;
  comandas: ComandaCredito[];
  abonos: AbonoCredito[];
}

export interface AbonoCreditoRespuesta {
  abono: AbonoCredito;
  cliente: ClienteCreditoDetalle;
  reutilizada?: boolean;
}

export interface ComprobanteCreditoRespuesta {
  idTrabajo: string;
  estado: string;
  clienteCreditoId: number;
}

export interface GastoMiscelaneo {
  id: string;
  fechaOperativa: string;
  fechaCreacion: string;
  concepto: string;
  montoCentavos: number;
  anulado: boolean;
  fechaAnulacion: string | null;
  motivoAnulacion: string | null;
}

export interface GastosDia {
  fechaOperativa: string;
  totalGastosCentavos: number;
  gastos: GastoMiscelaneo[];
  conceptosFrecuentes: string[];
}

export interface GuardarClienteCredito {
  nombre: string;
  nota: string;
  activo: boolean;
}

export interface BorradorAdicion {
  comandaId: string;
  lineas: LineaCarrito[];
  claveIdempotencia: string;
  actualizadoEn: string;
}

export interface ComandaResumen {
  id: string;
  fechaOperativa: string;
  numeroDiario: number;
  tipoPedido: TipoPedido;
  nombreCliente: string;
  totalCentavos: number;
  cargoEmpaqueCentavos: number;
  cantidadPlatos: number;
  estadoPago: EstadoPago;
  estadoImpresion: EstadoImpresion;
  fechaCreacion: string;
  fechaPago: string | null;
  reutilizada?: boolean;
  clienteCreditoId?: number | null;
}

export interface LineaComanda {
  id: number;
  productoId: number;
  nombreProducto: string;
  cantidad: number;
  precioUnitarioCentavos: number;
  subtotalCentavos: number;
  observaciones: string | null;
  numeroRonda: number;
}

export interface TrabajoImpresion {
  id: string;
  numeroIntento: number;
  tipoImpresion: 'ORIGINAL' | 'REIMPRESION' | 'ADICION' | 'REPORTE_DIARIO' | 'COMPROBANTE_CREDITO';
  estado: EstadoImpresion;
  fechaCreacion: string;
  fechaEnvio: string | null;
  fechaResultado: string | null;
  idTransporte: string | null;
  mensajeError: string | null;
  fechaReporte: string | null;
  numeroRonda: number;
}

export interface AdicionRespuesta {
  id: string;
  comandaId: string;
  numeroRonda: number;
  subtotalCentavos: number;
  trabajoImpresionId: string;
  comanda: ComandaResumen;
  reutilizada?: boolean;
}

export interface ComandaDetalle {
  resumen: ComandaResumen;
  lineas: LineaComanda[];
  trabajos: TrabajoImpresion[];
  cantidadPlatos: number;
}

export interface ListaComandas {
  pagina: number;
  tamanoPagina: number;
  total: number;
  items: ComandaResumen[];
}

export interface RespuestaSaludImpresora {
  estado: string;
  detalle: string;
  flagsCrudos: string;
}

export interface EstadoImpresionRespuesta {
  transporte: string;
  impresora: string;
  columnas: number;
  codePage: { escTId: number; encodingName: string };
  salud: RespuestaSaludImpresora;
  colaPendiente: number;
  colaEnProceso: number;
  colaEnviada: number;
  pruebasEnCurso: number;
  pruebasHabilitadas: boolean;
  ultimoTrabajo: TrabajoImpresion | null;
}

export interface LineaReporte {
  productoId: number;
  nombreProducto: string;
  precioUnitarioCentavos: number;
  cantidad: number;
  subtotalCentavos: number;
}

export interface LineaGastoReporte {
  concepto: string;
  montoCentavos: number;
  fechaCreacion: string;
}

export interface ReporteDiario {
  fechaOperativa: string;
  cantidadOrdenes: number;
  totalCentavos: number;
  productos: LineaReporte[];
  totalCreditoGeneradoCentavos?: number;
  totalAbonosCreditoCentavos?: number;
  gastos?: LineaGastoReporte[];
  totalGastosCentavos?: number;
  netoCentavos?: number;
}

export interface ProblemaDetalle {
  title?: string;
  detail?: string;
  status?: number;
}

export interface EntradaTrabajoImpresion {
  idTrabajo: string;
  numeroIntento?: number;
  estado: string;
}

export interface TicketPreview {
  comandaId: string | null;
  titulo: string;
  texto: string;
}

export interface RespuestaReporteImpresion {
  idTrabajo: string;
  estado: string;
  fechaOperativa: string;
}

export interface LoginAdminRespuesta {
  token: string;
  expiraEn: string;
}

export interface EstadoAdmin {
  version: string;
  uptimeSegundos: number;
  tamanoBaseDatosBytes: number;
  ultimoRespaldo: string | null;
  fechaUltimoRespaldo: string | null;
  saludImpresora: RespuestaSaludImpresora;
  colaPendiente: number;
  colaEnProceso: number;
  colaEnviada: number;
  ordenesHoy: number;
  totalHoyCentavos: number;
  totalCategorias: number;
  totalProductos: number;
  totalPlantillas: number;
}

export interface RespaldoAdmin {
  ruta: string;
  tamanoBytes: number;
  fecha: string;
}

export interface GuardarCategoria {
  nombre: string;
  orden: number;
  activa: boolean;
}

export interface GuardarProducto {
  categoriaId: number;
  nombre: string;
  unidad: string;
  precioCentavos: number;
  activo: boolean;
  orden: number;
  opcionesPreparacion: string[];
}

export interface ComponentePlantillaSolicitud {
  productoId: number;
  cantidad: number;
}

export interface GuardarPlantilla {
  nombre: string;
  activa: boolean;
  orden: number;
  componentes: ComponentePlantillaSolicitud[];
}

export interface PruebaEnviada {
  idPrueba: string;
  idTransporte: string | null;
  estado: string;
}

export interface PruebaAdminEstado {
  idPrueba: string;
  tipo: string;
  estado: string;
  idTransporte: string | null;
  mensaje: string | null;
  observaciones: string[];
  fechaCreacion: string;
  fechaActualizacion: string;
}
