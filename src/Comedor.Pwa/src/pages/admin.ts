import { api, ErrorApi } from '../api';
import { formatearCordobas, formatearFechaHora } from '../format';
import type {
  Categoria,
  ClienteCredito,
  EstadoAdmin,
  GuardarClienteCredito,
  GuardarPlantilla,
  Plantilla,
  Producto,
  PruebaAdminEstado,
  RespaldoAdmin,
} from '../models';
import { escapeHtml, mostrarCargando, toast } from '../ui';

const CLAVE_TOKEN = 'comedor.admin.token';
const CLAVE_EXPIRA = 'comedor.admin.expira';

type TabAdmin = 'productos' | 'categorias' | 'plantillas' | 'creditos' | 'servidor';

interface ComponenteEdicion {
  productoId: number;
  cantidad: number;
}

interface EdicionPlantilla {
  id: number | null;
  nombre: string;
  activa: boolean;
  orden: number;
  componentes: ComponenteEdicion[];
}

function leerSesion(): string | null {
  try {
    const token = sessionStorage.getItem(CLAVE_TOKEN);
    const expira = sessionStorage.getItem(CLAVE_EXPIRA);
    if (!token || !expira) {
      return null;
    }

    if (new Date(expira).getTime() <= Date.now()) {
      sessionStorage.removeItem(CLAVE_TOKEN);
      sessionStorage.removeItem(CLAVE_EXPIRA);
      return null;
    }

    return token;
  } catch {
    return null;
  }
}

function guardarSesion(token: string, expiraEn: string): void {
  try {
    sessionStorage.setItem(CLAVE_TOKEN, token);
    sessionStorage.setItem(CLAVE_EXPIRA, expiraEn);
  } catch {
    // La sesión seguirá en memoria mientras la pestaña esté abierta.
  }
}

function borrarSesion(): void {
  try {
    sessionStorage.removeItem(CLAVE_TOKEN);
    sessionStorage.removeItem(CLAVE_EXPIRA);
  } catch {
    // Sin acción.
  }
}

function aCentavos(valor: string): number | null {
  const normalizado = valor.replace(',', '.').trim();
  if (!/^\d+(\.\d{1,2})?$/.test(normalizado)) {
    return null;
  }

  return Math.round(Number(normalizado) * 100);
}

function aPrecio(centavos: number): string {
  return (centavos / 100).toFixed(2);
}

function inicialesProducto(nombre: string): string {
  const palabras = nombre.trim().split(/\s+/).filter((palabra) => palabra.length > 0);
  if (palabras.length === 0) {
    return '?';
  }

  const primera = palabras[0]!.charAt(0);
  const segunda = palabras.length > 1 ? palabras[1]!.charAt(0) : '';
  return `${primera}${segunda}`.toUpperCase();
}

function htmlMiniaturaProducto(producto?: Producto): string {
  const nombre = producto?.nombre ?? 'Nuevo producto';
  const imagenUrl = producto?.imagenUrl?.trim() || null;
  return `
    <div class="miniatura-producto" data-miniatura-producto="${producto ? producto.id : 'nuevo'}">
      ${imagenUrl ? `<img src="${escapeHtml(imagenUrl)}" alt="${escapeHtml(nombre)}" loading="lazy" />` : ''}
      <span class="miniatura-placeholder" ${imagenUrl ? 'hidden' : ''} aria-hidden="true">${escapeHtml(inicialesProducto(nombre))}</span>
    </div>
  `;
}

function normalizarTexto(valor: string): string {
  return valor
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLocaleLowerCase('es');
}

function leerArchivoImagen(raiz: ParentNode): File | null {
  const entrada = raiz.querySelector<HTMLInputElement>('input[type="file"][name="imagen"]');
  return entrada?.files?.[0] ?? null;
}

function detalleError(excepcion: unknown, respaldo: string): string {
  return excepcion instanceof ErrorApi
    ? `${excepcion.message}${excepcion.detalle ? ` ${excepcion.detalle}` : ''}`
    : respaldo;
}

function formatearBytes(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} B`;
  }

  if (bytes < 1024 * 1024) {
    return `${(bytes / 1024).toFixed(1)} KB`;
  }

  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function formatearUptime(segundos: number): string {
  const horas = Math.floor(segundos / 3600);
  const minutos = Math.floor((segundos % 3600) / 60);
  return `${horas} h ${minutos} min`;
}

function etiquetaTab(tab: TabAdmin): string {
  switch (tab) {
    case 'productos':
      return 'Productos';
    case 'categorias':
      return 'Categorías';
    case 'plantillas':
      return 'Platos rápidos';
    case 'creditos':
      return 'Créditos';
    default:
      return 'Servidor';
  }
}

export async function renderAdmin(contenedor: HTMLElement): Promise<() => void> {
  document.title = 'Administración — Comedor';

  let token = leerSesion();
  let tab: TabAdmin = 'productos';
  let cargando = false;
  let error = '';
  let mensajeLogin = '';
  let categorias: Categoria[] = [];
  let productos: Producto[] = [];
  let filtroProductos = '';
  let plantillas: Plantilla[] = [];
  let clientesCredito: ClienteCredito[] = [];
  let estado: EstadoAdmin | null = null;
  let edicionPlantilla: EdicionPlantilla | null = null;
  let prueba: PruebaAdminEstado | null = null;
  let respaldo: RespaldoAdmin | null = null;
  let temporizadorPrueba: number | undefined;
  let limpiado = false;

  const detenerPollPrueba = (): void => {
    if (temporizadorPrueba !== undefined) {
      window.clearInterval(temporizadorPrueba);
      temporizadorPrueba = undefined;
    }
  };

  const expirarSesion = (): void => {
    token = null;
    borrarSesion();
    detenerPollPrueba();
    prueba = null;
    error = '';
    mensajeLogin = 'La sesión administrativa expiró. Inicie sesión de nuevo.';
    renderLogin();
  };

  const manejarError = (excepcion: unknown): void => {
    if (excepcion instanceof ErrorApi && excepcion.estado === 401) {
      expirarSesion();
      return;
    }

    error = excepcion instanceof ErrorApi
      ? `${excepcion.message}${excepcion.detalle ? ` ${excepcion.detalle}` : ''}`
      : 'Ocurrió un error inesperado.';
    render();
    toast(error, 'error');
  };

  async function recargar(): Promise<void> {
    if (!token) {
      return;
    }

    cargando = true;
    try {
      const [nuevasCategorias, nuevosProductos, nuevasPlantillas, nuevosClientesCredito, nuevoEstado] = await Promise.all([
        api.adminCategorias(token),
        api.adminProductos(token),
        api.adminPlantillas(token),
        api.adminCreditosClientes(token),
        api.adminEstado(token),
      ]);

      if (limpiado) {
        return;
      }

      categorias = nuevasCategorias;
      productos = nuevosProductos;
      plantillas = nuevasPlantillas;
      clientesCredito = nuevosClientesCredito;
      estado = nuevoEstado;
      error = '';
    } catch (excepcion) {
      if (limpiado) {
        return;
      }

      if (excepcion instanceof ErrorApi && excepcion.estado === 401) {
        expirarSesion();
        return;
      }

      error = excepcion instanceof ErrorApi
        ? `${excepcion.message}${excepcion.detalle ? ` ${excepcion.detalle}` : ''}`
        : 'No se pudieron cargar los datos administrativos.';
    } finally {
      cargando = false;
    }
  }

  function render(): void {
    if (limpiado) {
      return;
    }

    if (!token) {
      renderLogin();
      return;
    }

    renderPanel();
  }

  function renderLogin(): void {
    if (limpiado) {
      return;
    }

    contenedor.innerHTML = `
      <section class="pagina-simple pagina-admin">
        <a class="boton-volver" href="#/" aria-label="Volver">←</a>
        <p class="etiqueta-superior">Administración</p>
        <h1>Ingresar PIN</h1>
        <p class="texto-suave">El PIN protege el catálogo, los respaldos y las pruebas de impresión.</p>

        ${mensajeLogin ? `<div class="mensaje-error"><strong>${escapeHtml(mensajeLogin)}</strong></div>` : ''}
        ${error ? `<div class="mensaje-error"><strong>${escapeHtml(error)}</strong></div>` : ''}

        <form id="login-admin" class="formulario-admin">
          <label class="campo">
            <span>PIN administrativo</span>
            <input id="pin-admin" type="password" inputmode="numeric" autocomplete="current-password" maxlength="12" minlength="4" required />
          </label>
          <button type="submit" class="boton-primario boton-ancho">Entrar</button>
        </form>
      </section>
    `;

    const formulario = contenedor.querySelector<HTMLFormElement>('#login-admin');
    formulario?.addEventListener('submit', (evento) => {
      evento.preventDefault();
      const pin = contenedor.querySelector<HTMLInputElement>('#pin-admin')?.value.trim() ?? '';
      void iniciarSesion(pin);
    });
  }

  async function iniciarSesion(pin: string): Promise<void> {
    if (!pin) {
      mensajeLogin = 'Escriba el PIN administrativo.';
      renderLogin();
      return;
    }

    mensajeLogin = '';
    error = '';
    cargando = true;
    renderLogin();

    try {
      const respuesta = await api.adminLogin(pin);
      token = respuesta.token;
      guardarSesion(respuesta.token, respuesta.expiraEn);
      tab = 'productos';
      await recargar();
      render();
      toast('Sesión administrativa iniciada.');
    } catch (excepcion) {
      cargando = false;
      mensajeLogin = excepcion instanceof ErrorApi
        ? `${excepcion.message}${excepcion.detalle ? ` ${excepcion.detalle}` : ''}`
        : 'No se pudo iniciar sesión.';
      renderLogin();
    }
  }

  async function cerrarSesion(): Promise<void> {
    const actual = token;
    token = null;
    borrarSesion();
    detenerPollPrueba();
    prueba = null;
    edicionPlantilla = null;
    renderLogin();

    if (actual) {
      try {
        await api.adminLogout(actual);
      } catch {
        // El token local ya se descartó; la sesión remota expira sola.
      }
    }

    toast('Sesión cerrada.');
  }

  function renderPanel(): void {
    const tabs = (['productos', 'categorias', 'plantillas', 'creditos', 'servidor'] as TabAdmin[])
      .map((valor) => `
        <button type="button" class="tab-admin ${tab === valor ? 'tab-admin-activo' : ''}" data-tab="${valor}">
          ${escapeHtml(etiquetaTab(valor))}
        </button>
      `)
      .join('');

    contenedor.innerHTML = `
      <section class="pagina-admin">
        <div class="barra-pagina">
          <a class="boton-volver" href="#/" aria-label="Volver">←</a>
          <div>
            <p class="etiqueta-superior">Administración</p>
            <h1>Comedor</h1>
          </div>
          <button type="button" class="boton-texto" id="cerrar-sesion">Salir</button>
        </div>

        <div class="tabs-admin">${tabs}</div>

        ${error ? `<div class="mensaje-error"><strong>${escapeHtml(error)}</strong></div>` : ''}
        ${cargando ? '<p class="texto-suave pequeno">Actualizando datos…</p>' : ''}

        <div id="contenido-admin">
          ${tab === 'productos' ? htmlProductos() : ''}
          ${tab === 'categorias' ? htmlCategorias() : ''}
          ${tab === 'plantillas' ? htmlPlantillas() : ''}
          ${tab === 'creditos' ? htmlCreditosClientes() : ''}
          ${tab === 'servidor' ? htmlServidor() : ''}
        </div>
      </section>
    `;

    conectarPanel();
    if (tab === 'plantillas') {
      conectarPlantillas();
    }

    if (tab === 'servidor' && edicionPlantilla) {
      edicionPlantilla = null;
    }
  }

  function htmlCategorias(): string {
    const filas = categorias.map((categoria) => `
      <form class="fila-admin" data-categoria-id="${categoria.id}">
        <label class="campo-admin">
          <span>Nombre</span>
          <input name="nombre" maxlength="80" value="${escapeHtml(categoria.nombre)}" required />
        </label>
        <label class="campo-admin campo-corto">
          <span>Orden</span>
          <input name="orden" type="number" min="0" max="100000" value="${categoria.orden}" />
        </label>
        <label class="check-admin">
          <input name="activa" type="checkbox" ${categoria.activa ? 'checked' : ''} />
          Activa
        </label>
        <div class="acciones-formulario">
          <button type="submit" class="boton-primario">Guardar</button>
          <button type="button" class="boton-texto" data-eliminar-categoria="${categoria.id}">Eliminar</button>
        </div>
      </form>
    `).join('');

    return `
      <form id="nueva-categoria" class="formulario-admin">
        <h2>Nueva categoría</h2>
        <div class="fila-campos">
          <label class="campo-admin">
            <span>Nombre</span>
            <input name="nombre" maxlength="80" required />
          </label>
          <label class="campo-admin campo-corto">
            <span>Orden</span>
            <input name="orden" type="number" min="0" max="100000" value="0" />
          </label>
          <label class="check-admin">
            <input name="activa" type="checkbox" checked />
            Activa
          </label>
        </div>
        <button type="submit" class="boton-primario">Crear categoría</button>
      </form>
      <div class="lista-admin">${filas || '<p class="texto-suave">No hay categorías.</p>'}</div>
    `;
  }

  function htmlProductos(): string {
    const opcionesCategorias = (seleccionada: number): string => categorias
      .map((categoria) => `<option value="${categoria.id}" ${categoria.id === seleccionada ? 'selected' : ''}>${escapeHtml(categoria.nombre)}</option>`)
      .join('');

    const consulta = normalizarTexto(filtroProductos.trim());
    const visibles = consulta
      ? productos.filter((producto) => normalizarTexto(producto.nombre).includes(consulta))
      : productos;

    const filas = productos.map((producto) => {
      const nombre = escapeHtml(producto.nombre);
      const coincide = !consulta || normalizarTexto(producto.nombre).includes(consulta);
      const accionImagen = producto.imagenUrl ? 'Cambiar' : 'Subir';
      return `
        <tr
          data-producto-id="${producto.id}"
          data-nombre-busqueda="${escapeHtml(normalizarTexto(producto.nombre))}"
          class="${producto.activo ? '' : 'producto-inactivo'}"
          ${coincide ? '' : 'hidden'}
        >
          <td class="celda-imagen-producto">
            <div class="controles-imagen-producto">
              ${htmlMiniaturaProducto(producto)}
              <div class="imagen-producto-acciones">
                <input
                  type="file"
                  name="imagen"
                  accept="image/jpeg,image/png,image/webp"
                  aria-label="Seleccionar imagen de ${nombre}"
                  hidden
                />
                <button
                  type="button"
                  class="boton-secundario boton-imagen"
                  data-elegir-imagen-producto="${producto.id}"
                  aria-label="${accionImagen} imagen de ${nombre}"
                >${accionImagen}</button>
                ${producto.imagenUrl
                  ? `<button type="button" class="boton-texto" data-quitar-imagen-producto="${producto.id}" aria-label="Quitar imagen de ${nombre}">Quitar</button>`
                  : ''}
              </div>
            </div>
          </td>
          <td>
            <input name="nombre" maxlength="120" required value="${escapeHtml(producto.nombre)}" aria-label="Nombre de ${nombre}" />
          </td>
          <td>
            <select name="categoriaId" aria-label="Categoría de ${nombre}">${opcionesCategorias(producto.categoriaId)}</select>
          </td>
          <td>
            <input name="unidad" maxlength="30" required value="${escapeHtml(producto.unidad)}" aria-label="Unidad de ${nombre}" />
          </td>
          <td>
            <input name="precio" inputmode="decimal" required value="${aPrecio(producto.precioCentavos)}" aria-label="Precio de ${nombre}" />
          </td>
          <td>
            <input
              name="opcionesPreparacion"
              maxlength="1000"
              placeholder="Ej. Revuelto, Frito"
              value="${escapeHtml((producto.opcionesPreparacion ?? []).join(', '))}"
              aria-label="Opciones de preparación de ${nombre}"
            />
          </td>
          <td>
            <input name="orden" type="number" min="0" max="100000" value="${producto.orden}" aria-label="Orden de ${nombre}" />
          </td>
          <td class="celda-activo-producto">
            <input name="activo" type="checkbox" ${producto.activo ? 'checked' : ''} aria-label="Activo: ${nombre}" />
          </td>
          <td class="celda-guardar-producto">
            <button
              type="button"
              class="boton-primario boton-guardar-producto"
              data-guardar-producto="${producto.id}"
              aria-label="Guardar ${nombre}"
            >Guardar</button>
          </td>
        </tr>
      `;
    }).join('');

    const mensajeVacio = productos.length === 0
      ? 'No hay productos.'
      : 'No hay productos que coincidan con la búsqueda.';

    return `
      <section class="productos-admin" id="productos-admin">
        <form id="nuevo-producto" class="productos-nuevo" aria-label="Nuevo producto">
          <h2 class="productos-nuevo-titulo">Nuevo producto</h2>
          <label class="campo-admin">
            <span>Nombre *</span>
            <input name="nombre" maxlength="120" required aria-label="Nombre del nuevo producto" />
          </label>
          <label class="campo-admin">
            <span>Categoría *</span>
            <select name="categoriaId" required aria-label="Categoría del nuevo producto">${opcionesCategorias(categorias[0]?.id ?? 0)}</select>
          </label>
          <label class="campo-admin">
            <span>Precio (C$) *</span>
            <input name="precio" inputmode="decimal" placeholder="0.00" required aria-label="Precio del nuevo producto" />
          </label>
          <label class="campo-admin">
            <span>Unidad *</span>
            <input name="unidad" maxlength="30" value="unidad" required aria-label="Unidad del nuevo producto" />
          </label>
          <div class="campo-admin campo-imagen-nuevo">
            <span>Imagen (opcional, JPG/PNG/WebP, máx. 2 MB)</span>
            <div class="imagen-producto-controles">
              ${htmlMiniaturaProducto()}
              <input type="file" name="imagen" accept="image/jpeg,image/png,image/webp" aria-label="Imagen del nuevo producto" />
            </div>
          </div>
          <button type="submit" class="boton-primario boton-agregar-producto" id="agregar-producto">Agregar producto</button>
        </form>

        <div class="buscador-productos">
          <input
            id="filtro-productos"
            type="search"
            placeholder="Buscar producto por nombre..."
            aria-label="Buscar producto por nombre"
            value="${escapeHtml(filtroProductos)}"
          />
          <span id="contador-productos" class="contador-productos" aria-live="polite">Mostrando ${visibles.length} de ${productos.length} productos</span>
        </div>

        <div class="tabla-productos-wrap">
          <table class="tabla-productos" id="tabla-productos">
            <colgroup>
              <col class="col-imagen-producto" />
              <col class="col-nombre-producto" />
              <col class="col-categoria-producto" />
              <col class="col-unidad-producto" />
              <col class="col-precio-producto" />
              <col class="col-opciones-producto" />
              <col class="col-orden-producto" />
              <col class="col-activo-producto" />
              <col class="col-guardar-producto" />
            </colgroup>
            <thead>
              <tr>
                <th scope="col">Imagen</th>
                <th scope="col">Nombre</th>
                <th scope="col">Categoría</th>
                <th scope="col">Unidad</th>
                <th scope="col">Precio (C$)</th>
                <th scope="col">Opciones de preparación</th>
                <th scope="col">Orden</th>
                <th scope="col">Activo</th>
                <th scope="col">Guardar</th>
              </tr>
            </thead>
            <tbody>
              ${filas}
              <tr id="fila-vacia-productos" class="fila-vacia-productos" ${visibles.length > 0 ? 'hidden' : ''}>
                <td colspan="9">${mensajeVacio}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>
    `;
  }

  function htmlPlantillas(): string {
    if (edicionPlantilla) {
      return htmlEditorPlantilla(edicionPlantilla);
    }

    const filas = plantillas.map((plantilla) => `
      <article class="fila-admin">
        <div>
          <strong>${escapeHtml(plantilla.nombre)}</strong>
          <p class="texto-suave pequeno">
            ${plantilla.activa ? 'Activa' : 'Inactiva'} · ${formatearCordobas(plantilla.precioTotalCentavos)}
          </p>
          <p class="texto-suave pequeno">${escapeHtml(plantilla.componentes.map((c) => `${c.cantidad} × ${c.nombreProducto}`).join(' · '))}</p>
        </div>
        <div class="acciones-formulario">
          <button type="button" class="boton-secundario" data-editar-plantilla="${plantilla.id}">Editar</button>
          <button type="button" class="boton-texto" data-eliminar-plantilla="${plantilla.id}">Eliminar</button>
        </div>
      </article>
    `).join('');

    return `
      <div class="barra-acciones-admin">
        <button type="button" class="boton-primario" id="nueva-plantilla" ${productos.length === 0 ? 'disabled' : ''}>Nueva plantilla</button>
      </div>
      <div class="lista-admin">${filas || '<p class="texto-suave">No hay platos rápidos.</p>'}</div>
    `;
  }

  function htmlEditorPlantilla(edicion: EdicionPlantilla): string {
    const opcionesProductos = (seleccionado: number): string => productos
      .map((producto) => `<option value="${producto.id}" ${producto.id === seleccionado ? 'selected' : ''}>${escapeHtml(producto.nombre)} (${formatearCordobas(producto.precioCentavos)})</option>`)
      .join('');

    const componentes = edicion.componentes.map((componente, indice) => `
      <div class="componente-admin">
        <label class="campo-admin">
          <span>Producto</span>
          <select data-componente-producto="${indice}">${opcionesProductos(componente.productoId)}</select>
        </label>
        <label class="campo-admin campo-corto">
          <span>Cantidad</span>
          <input type="number" min="1" max="99" value="${componente.cantidad}" data-componente-cantidad="${indice}" />
        </label>
        <button type="button" class="boton-texto" data-quitar-componente="${indice}">Quitar</button>
      </div>
    `).join('');

    return `
      <form id="editor-plantilla" class="formulario-admin">
        <h2>${edicion.id === null ? 'Nueva plantilla' : 'Editar plantilla'}</h2>
        <div class="fila-campos">
          <label class="campo-admin">
            <span>Nombre</span>
            <input id="plantilla-nombre" maxlength="120" value="${escapeHtml(edicion.nombre)}" required />
          </label>
          <label class="campo-admin campo-corto">
            <span>Orden</span>
            <input id="plantilla-orden" type="number" min="0" max="100000" value="${edicion.orden}" />
          </label>
          <label class="check-admin">
            <input id="plantilla-activa" type="checkbox" ${edicion.activa ? 'checked' : ''} />
            Activa
          </label>
        </div>
        <div class="componentes-admin">${componentes}</div>
        <div class="acciones-formulario">
          <button type="button" class="boton-secundario" id="agregar-componente">Agregar componente</button>
          <button type="submit" class="boton-primario">Guardar plantilla</button>
          <button type="button" class="boton-texto" id="cancelar-plantilla">Cancelar</button>
        </div>
      </form>
    `;
  }

  function htmlCreditosClientes(): string {
    const filas = clientesCredito.map((cliente) => `
      <form class="fila-admin" data-cliente-credito-id="${cliente.id}">
        <label class="campo-admin">
          <span>Nombre</span>
          <input name="nombre" maxlength="80" value="${escapeHtml(cliente.nombre)}" required />
        </label>
        <label class="campo-admin">
          <span>Nota</span>
          <input name="nota" maxlength="150" value="${escapeHtml(cliente.nota ?? '')}" />
        </label>
        <label class="check-admin">
          <input name="activo" type="checkbox" ${cliente.activo ? 'checked' : ''} />
          Activo
        </label>
        <p class="texto-suave pequeno">Saldo: ${formatearCordobas(cliente.saldoPendienteCentavos)} · ${cliente.ordenesPendientes} pendiente(s)</p>
        <div class="acciones-formulario">
          <button type="submit" class="boton-primario">Guardar</button>
        </div>
      </form>
    `).join('');

    return `
      <form id="nuevo-cliente-credito" class="formulario-admin">
        <h2>Nuevo cliente con crédito</h2>
        <div class="fila-campos">
          <label class="campo-admin">
            <span>Nombre</span>
            <input name="nombre" maxlength="80" required />
          </label>
          <label class="campo-admin">
            <span>Nota</span>
            <input name="nota" maxlength="150" />
          </label>
          <label class="check-admin">
            <input name="activo" type="checkbox" checked />
            Activo
          </label>
        </div>
        <button type="submit" class="boton-primario">Crear cliente</button>
      </form>
      <div class="lista-admin">${filas || '<p class="texto-suave">No hay clientes con crédito.</p>'}</div>
    `;
  }

  function htmlServidor(): string {
    if (!estado) {
      return `<p class="cargando">Cargando estado…</p>`;
    }

    return `
      <div class="tarjetas-resumen">
        <div class="tarjeta-resumen">
          <span>Versión</span>
          <strong>${escapeHtml(estado.version)}</strong>
        </div>
        <div class="tarjeta-resumen">
          <span>En funcionamiento</span>
          <strong>${escapeHtml(formatearUptime(estado.uptimeSegundos))}</strong>
        </div>
        <div class="tarjeta-resumen">
          <span>Órdenes de hoy</span>
          <strong>${estado.ordenesHoy}</strong>
        </div>
        <div class="tarjeta-resumen">
          <span>Vendido hoy</span>
          <strong>${formatearCordobas(estado.totalHoyCentavos)}</strong>
        </div>
      </div>

      <div class="ficha-orden">
        <div class="fila-estado"><span>Base de datos</span><strong>${escapeHtml(formatearBytes(estado.tamanoBaseDatosBytes))}</strong></div>
        <div class="fila-estado"><span>Cola pendiente</span><strong>${estado.colaPendiente}</strong></div>
        <div class="fila-estado"><span>En proceso / enviada</span><strong>${estado.colaEnProceso} / ${estado.colaEnviada}</strong></div>
        <div class="fila-estado"><span>Impresora</span><span class="badge ${estado.saludImpresora.estado === 'Ok' ? 'estado-verificado' : 'estado-error'}">${escapeHtml(estado.saludImpresora.estado)}</span></div>
        <p class="texto-suave pequeno">${escapeHtml(estado.saludImpresora.detalle)}</p>
        <div class="fila-estado"><span>Último respaldo</span><strong>${estado.fechaUltimoRespaldo ? formatearFechaHora(estado.fechaUltimoRespaldo) : 'Ninguno'}</strong></div>
        ${estado.ultimoRespaldo ? `<p class="texto-suave pequeno">${escapeHtml(estado.ultimoRespaldo)}</p>` : ''}
        <div class="fila-estado"><span>Categorías / productos / platos</span><strong>${estado.totalCategorias} / ${estado.totalProductos} / ${estado.totalPlantillas}</strong></div>
      </div>

      <div class="acciones-orden">
        <button type="button" class="boton-primario" id="respaldar-ahora">Respaldar ahora</button>
        <button type="button" class="boton-secundario" id="actualizar-admin">Actualizar estado</button>
        <button type="button" class="boton-secundario" id="probar-impresion">Probar impresión (ticket)</button>
      </div>

      ${respaldo ? `<div class="aviso">Respaldo creado: ${escapeHtml(respaldo.ruta)} (${escapeHtml(formatearBytes(respaldo.tamanoBytes))}).</div>` : ''}

      ${prueba ? `
        <div class="ficha-orden">
          <div class="fila-estado">
            <span>Prueba de impresión</span>
            <span class="badge ${prueba.estado === 'VERIFICADO' ? 'estado-verificado' : prueba.estado === 'ERROR' ? 'estado-error' : prueba.estado === 'RESULTADO_INCIERTO' ? 'estado-incierto' : 'estado-proceso'}">${escapeHtml(prueba.estado)}</span>
          </div>
          ${prueba.mensaje ? `<p class="texto-suave pequeno">${escapeHtml(prueba.mensaje)}</p>` : ''}
          ${prueba.observaciones.length > 0 ? `<p class="texto-suave pequeno">${escapeHtml(prueba.observaciones.join(' · '))}</p>` : ''}
        </div>
      ` : ''}
    `;
  }

  function conectarPanel(): void {
    contenedor.querySelector('#cerrar-sesion')?.addEventListener('click', () => {
      void cerrarSesion();
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-tab]').forEach((boton) => {
      boton.addEventListener('click', () => {
        tab = (boton.dataset.tab as TabAdmin) ?? 'productos';
        edicionPlantilla = null;
        render();
      });
    });

    if (tab === 'categorias') {
      conectarCategorias();
    }

    if (tab === 'productos') {
      conectarProductos();
    }

    if (tab === 'creditos') {
      conectarCreditos();
    }

    if (tab === 'servidor') {
      conectarServidor();
    }
  }

  function leerClienteCreditoFormulario(formulario: HTMLFormElement): GuardarClienteCredito {
    const datos = new FormData(formulario);
    return {
      nombre: String(datos.get('nombre') ?? '').trim(),
      nota: String(datos.get('nota') ?? '').trim(),
      activo: datos.get('activo') === 'on',
    };
  }

  function conectarCreditos(): void {
    const nuevo = contenedor.querySelector<HTMLFormElement>('#nuevo-cliente-credito');
    nuevo?.addEventListener('submit', (evento) => {
      evento.preventDefault();
      const datos = leerClienteCreditoFormulario(nuevo);
      if (!datos.nombre) {
        toast('Escriba el nombre del cliente.', 'error');
        return;
      }

      void (async () => {
        try {
          await api.adminCrearClienteCredito(token!, datos);
          await recargar();
          render();
          toast('Cliente de crédito creado.');
        } catch (excepcion) {
          manejarError(excepcion);
        }
      })();
    });

    contenedor.querySelectorAll<HTMLFormElement>('[data-cliente-credito-id]').forEach((formulario) => {
      formulario.addEventListener('submit', (evento) => {
        evento.preventDefault();
        const datos = leerClienteCreditoFormulario(formulario);
        if (!datos.nombre) {
          toast('Escriba el nombre del cliente.', 'error');
          return;
        }

        void (async () => {
          try {
            await api.adminActualizarClienteCredito(
              token!,
              Number(formulario.dataset.clienteCreditoId),
              datos,
            );
            await recargar();
            render();
            toast('Cliente de crédito guardado.');
          } catch (excepcion) {
            manejarError(excepcion);
          }
        })();
      });
    });
  }

  function leerCategoriaFormulario(formulario: HTMLFormElement): { nombre: string; orden: number; activa: boolean } {
    const datos = new FormData(formulario);
    return {
      nombre: String(datos.get('nombre') ?? '').trim(),
      orden: Number.parseInt(String(datos.get('orden') ?? '0'), 10) || 0,
      activa: datos.get('activa') === 'on',
    };
  }

  function leerProductoFormulario(raiz: ParentNode): {
    categoriaId: number;
    nombre: string;
    unidad: string;
    precioCentavos: number | null;
    activo: boolean;
    orden: number;
    opcionesPreparacion: string[];
  } {
    const valor = (selector: string): string => raiz.querySelector<HTMLInputElement | HTMLSelectElement>(selector)?.value ?? '';
    const activo = raiz.querySelector<HTMLInputElement>('[name="activo"]')?.checked ?? true;
    const ordenTexto = valor('[name="orden"]').trim();
    return {
      categoriaId: Number.parseInt(valor('[name="categoriaId"]'), 10) || 0,
      nombre: valor('[name="nombre"]').trim(),
      unidad: valor('[name="unidad"]').trim(),
      precioCentavos: aCentavos(valor('[name="precio"]')),
      activo,
      orden: ordenTexto === '' ? 0 : Number.parseInt(ordenTexto, 10) || 0,
      opcionesPreparacion: valor('[name="opcionesPreparacion"]')
        .split(',')
        .map((opcion) => opcion.trim())
        .filter((opcion) => opcion.length > 0),
    };
  }

  function validarOpcionesPreparacion(opciones: string[]): string | null {
    if (opciones.length > 12) {
      return 'Un producto no puede tener más de 12 opciones de preparación.';
    }

    if (opciones.some((opcion) => opcion.length > 40)) {
      return 'Cada opción de preparación debe tener 40 caracteres como máximo.';
    }

    return null;
  }

  function conectarCategorias(): void {
    const nueva = contenedor.querySelector<HTMLFormElement>('#nueva-categoria');
    nueva?.addEventListener('submit', (evento) => {
      evento.preventDefault();
      const datos = leerCategoriaFormulario(nueva);
      void (async () => {
        try {
          await api.adminCrearCategoria(token!, datos);
          await recargar();
          render();
          toast('Categoría creada.');
        } catch (excepcion) {
          manejarError(excepcion);
        }
      })();
    });

    contenedor.querySelectorAll<HTMLFormElement>('[data-categoria-id]').forEach((formulario) => {
      formulario.addEventListener('submit', (evento) => {
        evento.preventDefault();
        const datos = leerCategoriaFormulario(formulario);
        void (async () => {
          try {
            await api.adminActualizarCategoria(token!, Number(formulario.dataset.categoriaId), datos);
            await recargar();
            render();
            toast('Categoría guardada.');
          } catch (excepcion) {
            manejarError(excepcion);
          }
        })();
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-eliminar-categoria]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const id = Number(boton.dataset.eliminarCategoria);
        if (!window.confirm('¿Eliminar esta categoría? Si tiene productos no se podrá eliminar.')) {
          return;
        }

        void (async () => {
          try {
            await api.adminEliminarCategoria(token!, id);
            await recargar();
            render();
            toast('Categoría eliminada.');
          } catch (excepcion) {
            manejarError(excepcion);
          }
        })();
      });
    });
  }

  function conectarProductos(): void {
    const conectarMiniaturas = (): void => {
      contenedor.querySelectorAll<HTMLElement>('.miniatura-producto').forEach((miniatura) => {
        const imagen = miniatura.querySelector<HTMLImageElement>('img');
        const placeholder = miniatura.querySelector<HTMLElement>('.miniatura-placeholder');
        imagen?.addEventListener('error', () => {
          imagen.hidden = true;
          if (placeholder) {
            placeholder.hidden = false;
          }
        });
      });
    };

    interface PosicionScroll {
      pagina: number;
      tabla: number;
      horizontal: number;
    }

    const capturarScroll = (): PosicionScroll => {
      const wrap = contenedor.querySelector<HTMLElement>('.tabla-productos-wrap');
      return {
        pagina: typeof window.scrollY === 'number' ? window.scrollY : 0,
        tabla: wrap?.scrollTop ?? 0,
        horizontal: wrap?.scrollLeft ?? 0,
      };
    };

    const restaurarScroll = (posicion: PosicionScroll): void => {
      if (posicion.pagina > 0) {
        try {
          window.scrollTo(0, posicion.pagina);
        } catch {
          void 0;
        }
      }

      const wrap = contenedor.querySelector<HTMLElement>('.tabla-productos-wrap');
      if (wrap) {
        wrap.scrollTop = posicion.tabla;
        wrap.scrollLeft = posicion.horizontal;
      }
    };

    const guardarConImagen = async (
      raiz: ParentNode,
      guardar: () => Promise<Producto>,
      mensajeExito: string,
      mensajeErrorImagen: string,
      boton?: HTMLButtonElement | null,
      textoOcupado = 'Guardando…',
    ): Promise<void> => {
      if (boton?.disabled) {
        return;
      }

      const textoOriginal = boton?.textContent ?? '';
      const archivo = leerArchivoImagen(raiz);
      const posicionScroll = capturarScroll();
      if (boton) {
        boton.disabled = true;
        boton.textContent = textoOcupado;
      }

      let productoGuardado: Producto;
      try {
        productoGuardado = await guardar();
      } catch (excepcion) {
        if (boton) {
          boton.disabled = false;
          boton.textContent = textoOriginal;
        }

        manejarError(excepcion);
        return;
      }

      let errorImagen: string | null = null;
      if (archivo) {
        try {
          await api.adminSubirImagenProducto(token!, productoGuardado.id, archivo);
        } catch (excepcion) {
          if (excepcion instanceof ErrorApi && excepcion.estado === 401) {
            expirarSesion();
            return;
          }

          errorImagen = detalleError(excepcion, 'No se pudo subir la imagen.');
        }
      }

      await recargar();
      render();
      restaurarScroll(posicionScroll);
      if (errorImagen) {
        toast(`${mensajeErrorImagen}: ${errorImagen}`, 'error');
      } else {
        toast(mensajeExito);
      }
    };

    const actualizarFiltroProductos = (): void => {
      const consulta = normalizarTexto(filtroProductos.trim());
      let visibles = 0;
      contenedor.querySelectorAll<HTMLTableRowElement>('#tabla-productos tbody tr[data-producto-id]').forEach((fila) => {
        const coincide = !consulta || (fila.dataset.nombreBusqueda ?? '').includes(consulta);
        fila.hidden = !coincide;
        if (coincide) {
          visibles++;
        }
      });

      const contador = contenedor.querySelector<HTMLElement>('#contador-productos');
      if (contador) {
        contador.textContent = `Mostrando ${visibles} de ${productos.length} productos`;
      }

      const vacia = contenedor.querySelector<HTMLTableRowElement>('#fila-vacia-productos');
      if (vacia) {
        vacia.hidden = visibles > 0;
        const celda = vacia.querySelector('td');
        if (celda) {
          celda.textContent = productos.length === 0
            ? 'No hay productos.'
            : 'No hay productos que coincidan con la búsqueda.';
        }
      }
    };

    conectarMiniaturas();

    const filtro = contenedor.querySelector<HTMLInputElement>('#filtro-productos');
    filtro?.addEventListener('input', () => {
      filtroProductos = filtro.value;
      actualizarFiltroProductos();
    });

    const nuevo = contenedor.querySelector<HTMLFormElement>('#nuevo-producto');
    nuevo?.addEventListener('submit', (evento) => {
      evento.preventDefault();
      const boton = nuevo.querySelector<HTMLButtonElement>('button[type="submit"]');
      if (boton?.disabled) {
        return;
      }

      const datos = leerProductoFormulario(nuevo);
      if (!datos.nombre) {
        toast('Escriba el nombre del producto.', 'error');
        return;
      }

      if (!datos.categoriaId) {
        toast('Seleccione una categoría.', 'error');
        return;
      }

      if (datos.precioCentavos === null) {
        toast('Escriba un precio válido, por ejemplo 18.50.', 'error');
        return;
      }

      if (!datos.unidad) {
        toast('Escriba la unidad del producto.', 'error');
        return;
      }

      void guardarConImagen(
        nuevo,
        () => api.adminCrearProducto(token!, {
          categoriaId: datos.categoriaId,
          nombre: datos.nombre,
          unidad: datos.unidad,
          precioCentavos: datos.precioCentavos!,
          activo: true,
          orden: 999,
          opcionesPreparacion: [],
        }),
        'Producto creado.',
        'Producto creado, pero no se pudo subir la imagen',
        boton,
        'Creando…',
      );
    });

    contenedor.querySelectorAll<HTMLTableRowElement>('#tabla-productos tbody tr[data-producto-id]').forEach((fila) => {
      const boton = fila.querySelector<HTMLButtonElement>('[data-guardar-producto]');
      boton?.addEventListener('click', () => {
        if (boton.disabled) {
          return;
        }

        const datos = leerProductoFormulario(fila);
        if (!datos.nombre) {
          toast('El nombre del producto es obligatorio.', 'error');
          return;
        }

        if (!datos.unidad) {
          toast('La unidad es obligatoria.', 'error');
          return;
        }

        if (datos.precioCentavos === null) {
          toast('Escriba un precio válido, por ejemplo 18.50.', 'error');
          return;
        }

        const errorOpciones = validarOpcionesPreparacion(datos.opcionesPreparacion);
        if (errorOpciones) {
          toast(errorOpciones, 'error');
          return;
        }

        void guardarConImagen(
          fila,
          () => api.adminActualizarProducto(token!, Number(fila.dataset.productoId), {
            categoriaId: datos.categoriaId,
            nombre: datos.nombre,
            unidad: datos.unidad,
            precioCentavos: datos.precioCentavos!,
            activo: datos.activo,
            orden: datos.orden,
            opcionesPreparacion: datos.opcionesPreparacion,
          }),
          'Producto guardado.',
          'Producto guardado, pero no se pudo subir la imagen',
          boton,
        );
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-elegir-imagen-producto]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const fila = boton.closest<HTMLElement>('[data-producto-id]');
        fila?.querySelector<HTMLInputElement>('input[type="file"][name="imagen"]')?.click();
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-quitar-imagen-producto]').forEach((boton) => {
      boton.addEventListener('click', () => {
        if (boton.disabled) {
          return;
        }

        const id = Number(boton.dataset.quitarImagenProducto);
        const posicionScroll = capturarScroll();
        boton.disabled = true;
        void (async () => {
          try {
            await api.adminEliminarImagenProducto(token!, id);
            await recargar();
            render();
            restaurarScroll(posicionScroll);
            toast('Imagen eliminada.');
          } catch (excepcion) {
            manejarError(excepcion);
          }
        })();
      });
    });
  }

  function conectarPlantillas(): void {
    contenedor.querySelector('#nueva-plantilla')?.addEventListener('click', () => {
      const primerProducto = productos[0];
      edicionPlantilla = {
        id: null,
        nombre: '',
        activa: true,
        orden: 0,
        componentes: primerProducto ? [{ productoId: primerProducto.id, cantidad: 1 }] : [],
      };
      render();
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-editar-plantilla]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const plantilla = plantillas.find((p) => p.id === Number(boton.dataset.editarPlantilla));
        if (!plantilla) {
          return;
        }

        edicionPlantilla = {
          id: plantilla.id,
          nombre: plantilla.nombre,
          activa: plantilla.activa,
          orden: plantilla.orden,
          componentes: plantilla.componentes.map((c) => ({
            productoId: c.productoId,
            cantidad: c.cantidad,
          })),
        };
        render();
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-eliminar-plantilla]').forEach((boton) => {
      boton.addEventListener('click', () => {
        const id = Number(boton.dataset.eliminarPlantilla);
        if (!window.confirm('¿Eliminar esta plantilla de plato rápido?')) {
          return;
        }

        void (async () => {
          try {
            await api.adminEliminarPlantilla(token!, id);
            await recargar();
            render();
            toast('Plantilla eliminada.');
          } catch (excepcion) {
            manejarError(excepcion);
          }
        })();
      });
    });

    const editor = contenedor.querySelector<HTMLFormElement>('#editor-plantilla');
    if (!editor || !edicionPlantilla) {
      return;
    }

    const nombre = contenedor.querySelector<HTMLInputElement>('#plantilla-nombre');
    const orden = contenedor.querySelector<HTMLInputElement>('#plantilla-orden');
    const activa = contenedor.querySelector<HTMLInputElement>('#plantilla-activa');
    nombre?.addEventListener('input', () => {
      if (edicionPlantilla) edicionPlantilla.nombre = nombre.value;
    });
    orden?.addEventListener('input', () => {
      if (edicionPlantilla) edicionPlantilla.orden = Number.parseInt(orden.value, 10) || 0;
    });
    activa?.addEventListener('change', () => {
      if (edicionPlantilla) edicionPlantilla.activa = activa.checked;
    });

    contenedor.querySelectorAll<HTMLSelectElement>('[data-componente-producto]').forEach((select) => {
      select.addEventListener('change', () => {
        if (!edicionPlantilla) return;
        const indice = Number(select.dataset.componenteProducto);
        const componente = edicionPlantilla.componentes[indice];
        if (componente) componente.productoId = Number(select.value);
      });
    });

    contenedor.querySelectorAll<HTMLInputElement>('[data-componente-cantidad]').forEach((entrada) => {
      entrada.addEventListener('input', () => {
        if (!edicionPlantilla) return;
        const indice = Number(entrada.dataset.componenteCantidad);
        const componente = edicionPlantilla.componentes[indice];
        if (componente) componente.cantidad = Number.parseInt(entrada.value, 10) || 0;
      });
    });

    contenedor.querySelectorAll<HTMLButtonElement>('[data-quitar-componente]').forEach((boton) => {
      boton.addEventListener('click', () => {
        if (!edicionPlantilla) return;
        edicionPlantilla.componentes.splice(Number(boton.dataset.quitarComponente), 1);
        render();
      });
    });

    contenedor.querySelector('#agregar-componente')?.addEventListener('click', () => {
      if (!edicionPlantilla) return;
      const usados = new Set(edicionPlantilla.componentes.map((c) => c.productoId));
      const disponible = productos.find((p) => !usados.has(p.id));
      if (!disponible) {
        toast('Todos los productos ya están en la plantilla.', 'error');
        return;
      }

      edicionPlantilla.componentes.push({ productoId: disponible.id, cantidad: 1 });
      render();
    });

    contenedor.querySelector('#cancelar-plantilla')?.addEventListener('click', () => {
      edicionPlantilla = null;
      render();
    });

    editor.addEventListener('submit', (evento) => {
      evento.preventDefault();
      if (!edicionPlantilla) return;
      if (!edicionPlantilla.nombre.trim()) {
        toast('Escriba el nombre de la plantilla.', 'error');
        return;
      }

      const componentes = edicionPlantilla.componentes;
      if (componentes.length === 0) {
        toast('Agregue al menos un componente.', 'error');
        return;
      }

      if (componentes.some((c) => c.productoId <= 0 || c.cantidad < 1 || c.cantidad > 99)) {
        toast('Revise los productos y cantidades de la plantilla.', 'error');
        return;
      }

      if (new Set(componentes.map((c) => c.productoId)).size !== componentes.length) {
        toast('No repita el mismo producto en la plantilla.', 'error');
        return;
      }

      const datos: GuardarPlantilla = {
        nombre: edicionPlantilla.nombre.trim(),
        activa: edicionPlantilla.activa,
        orden: edicionPlantilla.orden,
        componentes: componentes.map((c) => ({ productoId: c.productoId, cantidad: c.cantidad })),
      };

      void (async () => {
        try {
          if (edicionPlantilla?.id === null) {
            await api.adminCrearPlantilla(token!, datos);
            toast('Plantilla creada.');
          } else if (edicionPlantilla) {
            await api.adminActualizarPlantilla(token!, edicionPlantilla.id, datos);
            toast('Plantilla guardada.');
          }

          edicionPlantilla = null;
          await recargar();
          render();
        } catch (excepcion) {
          manejarError(excepcion);
        }
      })();
    });
  }

  function conectarServidor(): void {
    contenedor.querySelector('#actualizar-admin')?.addEventListener('click', () => {
      void (async () => {
        await recargar();
        render();
        toast('Estado actualizado.');
      })();
    });

    contenedor.querySelector('#respaldar-ahora')?.addEventListener('click', () => {
      void (async () => {
        try {
          respaldo = await api.adminRespaldo(token!);
          await recargar();
          render();
          toast('Respaldo creado.');
        } catch (excepcion) {
          manejarError(excepcion);
        }
      })();
    });

    contenedor.querySelector('#probar-impresion')?.addEventListener('click', () => {
      void (async () => {
        try {
          const enviada = await api.adminPruebaImpresion(token!, 'ticket');
          prueba = {
            idPrueba: enviada.idPrueba,
            tipo: 'ticket',
            estado: enviada.estado,
            idTransporte: enviada.idTransporte,
            mensaje: null,
            observaciones: [],
            fechaCreacion: new Date().toISOString(),
            fechaActualizacion: new Date().toISOString(),
          };
          render();
          iniciarPollPrueba(enviada.idPrueba);
        } catch (excepcion) {
          manejarError(excepcion);
        }
      })();
    });
  }

  function iniciarPollPrueba(idPrueba: string): void {
    detenerPollPrueba();
    const inicio = Date.now();
    temporizadorPrueba = window.setInterval(() => {
      if (!token || limpiado) {
        detenerPollPrueba();
        return;
      }

      void (async () => {
        try {
          prueba = await api.adminPruebaEstado(token!, idPrueba);
          render();
          if (prueba.estado !== 'ENVIADO' || Date.now() - inicio > 45000) {
            detenerPollPrueba();
          }
        } catch (excepcion) {
          detenerPollPrueba();
          manejarError(excepcion);
        }
      })();
    }, 1500);
  }

  if (token) {
    mostrarCargando(contenedor, 'Cargando administración…');
    await recargar();
  }

  render();

  return () => {
    limpiado = true;
    detenerPollPrueba();
  };
}
