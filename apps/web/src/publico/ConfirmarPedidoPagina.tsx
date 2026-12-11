import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, useLocation, useNavigate, useOutletContext, useParams } from 'react-router';
import { ErrorApi } from '../api/cliente';
import { formatearPrecio } from '../menu/precio';
import type { Identidad } from '../restaurante/api';
import { claveDirectorio, obtenerDirectorio } from './api';
import {
  cancelarPedido,
  confirmarPedido,
  obtenerPedido,
  reenviarCodigo,
  type CodigoReenviado,
  type PedidoPublico,
} from './apiPedidos';
import estilos from './ConfirmarPedidoPagina.module.css';
import { EncabezadoPublico } from './EncabezadoPublico';
import { PiePublico } from './PiePublico';
import { enlaceWhatsApp, formatearWhatsApp } from './whatsApp';

export const CODIGO_DE_4_DIGITOS = 'El código debe tener 4 dígitos';
export const ERROR_RED_CONFIRMAR = 'No se pudo confirmar el pedido. Inténtalo de nuevo.';
export const ERROR_RED_REENVIAR = 'No se pudo pedir otro código. Inténtalo de nuevo.';
export const ENVIO_FALLIDO = 'No pudimos enviarte el código. Pide otro';
export const PEDIDO_EXPIRADO = 'Tu pedido expiró. Vuelve a hacerlo';
export const AVISO_LISTO = 'Te avisaremos por WhatsApp cuando esté listo para recoger';
export const TIENES_PRISA = '¿Tienes prisa? Escríbenos';
export const PEDIDO_NO_ENCONTRADO = 'Pedido no encontrado';
export const SIN_REENVIOS = 'Ya no puedes pedir más códigos para este pedido';
export const ERROR_RED_CANCELAR = 'No se pudo cancelar el pedido. Inténtalo de nuevo.';

/** Estados en que el pedido ya fue confirmado (016/RF-18): se muestra la vista de confirmado. */
const ESTADOS_CONFIRMADOS = new Set(['Confirmada', 'EnPreparacion', 'ListaParaEntrega', 'Entregada']);

/** Estado con que `PedidoPagina` llega aquí tras registrar (016/RF-16): sólo para la primera vista. */
export type EstadoNavegacionConfirmacion = { codigoEnviado?: boolean; codigoPrueba?: string };

export function claveConsultaPedido(slug: string, sucursal: string, id: string) {
  return ['pedido-publico', slug, sucursal, id] as const;
}

const CUATRO_DIGITOS = /^[0-9]{4}$/;

/** `/r/{slug}/s/{sucursal}/pedido/{id}/confirmar`: captura del código de WhatsApp (016/RF-16 a RF-18). */
export function ConfirmarPedidoPagina() {
  const identidad = useOutletContext<Identidad>();
  const { sucursal: slugSucursal = '', pedido: id = '' } = useParams();
  const slug = identidad.slug;
  const ubicacion = useLocation();
  const navegar = useNavigate();
  // El estado de navegación se lee una sola vez y se borra del historial: al recargar nunca reaparece un código de
  // pruebas viejo (016/RF-17).
  const [estadoInicial] = useState(() => (ubicacion.state ?? {}) as EstadoNavegacionConfirmacion);
  useEffect(() => {
    if (ubicacion.state) void navegar(ubicacion.pathname, { replace: true, state: null });
  }, [ubicacion.state, ubicacion.pathname, navegar]);
  const consultas = useQueryClient();
  const clave = claveConsultaPedido(slug, slugSucursal, id);

  const [codigo, setCodigo] = useState('');
  const [errorCodigo, setErrorCodigo] = useState<string | null>(null);
  const [errorReenvio, setErrorReenvio] = useState<string | null>(null);
  // 016/RF-17: en modo de pruebas el servidor devuelve el código; se muestra el último recibido.
  const [codigoPrueba, setCodigoPrueba] = useState<string | undefined>(estadoInicial.codigoPrueba);
  const confirmando = useRef(false);
  const [preguntaCancelar, setPreguntaCancelar] = useState(false);
  const [errorCancelacion, setErrorCancelacion] = useState<string | null>(null);

  const pedido = useQuery({
    queryKey: clave,
    queryFn: () => obtenerPedido(slug, slugSucursal, id),
    retry: (fallos, error) => !(error instanceof ErrorApi && error.estado < 500) && fallos < 1,
  });
  const directorio = useQuery({ queryKey: claveDirectorio(slug), queryFn: () => obtenerDirectorio(slug) });
  const sucursal = directorio.data?.find((s) => s.slug === slugSucursal);

  const confirmacion = useMutation({
    mutationFn: (valor: string) => confirmarPedido(slug, slugSucursal, id, valor),
    onSuccess: () => {
      setErrorCodigo(null);
      consultas.setQueryData<PedidoPublico>(clave, (actual) =>
        actual ? { ...actual, estado: 'Confirmada', verificacion: null } : actual,
      );
    },
    onError: (error) => {
      if (!(error instanceof ErrorApi)) {
        setErrorCodigo(ERROR_RED_CONFIRMAR);
        return;
      }
      setErrorCodigo(error.errores.codigo?.[0] ?? error.detalle ?? error.titulo);
      // Un 409 puede venir de un pedido que ya expiró o se confirmó: se vuelve a consultar su estado.
      if (error.estado === 409 || error.estado === 404) void consultas.invalidateQueries({ queryKey: clave });
    },
    onSettled: () => {
      confirmando.current = false;
    },
  });

  const reenvio = useMutation({
    mutationFn: () => reenviarCodigo(slug, slugSucursal, id),
    onSuccess: (respuesta: CodigoReenviado) => {
      setErrorReenvio(null);
      setErrorCodigo(null);
      setCodigo('');
      setCodigoPrueba(respuesta.codigoPrueba);
      consultas.setQueryData<PedidoPublico>(clave, (actual) =>
        actual
          ? {
              ...actual,
              verificacion: {
                venceEn: respuesta.venceEn,
                intentosRestantes: 3,
                reenviosRestantes: respuesta.reenviosRestantes,
                ultimoEnvioFallido: !respuesta.codigoEnviado,
              },
            }
          : actual,
      );
    },
    onError: (error) => {
      setErrorReenvio(error instanceof ErrorApi ? (error.detalle ?? error.titulo) : ERROR_RED_REENVIAR);
      if (error instanceof ErrorApi && error.estado === 409) void consultas.invalidateQueries({ queryKey: clave });
    },
  });

  // 018/RF-15, RF-16: el cliente cancela su pedido pendiente; si ya no lo está, se vuelve a consultar su estado.
  const cancelacion = useMutation({
    mutationFn: () => cancelarPedido(slug, slugSucursal, id),
    onSuccess: (respuesta) => {
      setErrorCancelacion(null);
      setPreguntaCancelar(false);
      consultas.setQueryData<PedidoPublico>(clave, respuesta);
    },
    onError: (error) => {
      setPreguntaCancelar(false);
      setErrorCancelacion(error instanceof ErrorApi ? (error.detalle ?? error.titulo) : ERROR_RED_CANCELAR);
      if (error instanceof ErrorApi && (error.estado === 409 || error.estado === 404))
        void consultas.invalidateQueries({ queryKey: clave });
    },
  });

  function alConfirmar(evento: FormEvent<HTMLFormElement>) {
    evento.preventDefault();
    if (confirmando.current) return;
    const valor = codigo.trim();
    if (!CUATRO_DIGITOS.test(valor)) {
      setErrorCodigo(CODIGO_DE_4_DIGITOS);
      return;
    }
    confirmando.current = true;
    confirmacion.mutate(valor);
  }

  const enlaceMenu = `/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(slugSucursal)}`;
  const datos = pedido.data;
  const verificacion = datos?.verificacion ?? null;
  const envioFallido = verificacion ? verificacion.ultimoEnvioFallido : estadoInicial.codigoEnviado === false;
  const sinReenvios = verificacion !== null && verificacion.reenviosRestantes === 0;

  return (
    <div className={estilos.pagina}>
      <EncabezadoPublico identidad={identidad} />
      <main className={estilos.contenido}>
        {pedido.isPending && <p>Cargando…</p>}
        {pedido.isError && (
          <div role="alert">
            <p className={estilos.aviso}>
              {pedido.error instanceof ErrorApi && pedido.error.estado === 404
                ? PEDIDO_NO_ENCONTRADO
                : 'No se pudo cargar tu pedido. Inténtalo de nuevo.'}
            </p>
            <Link className={estilos.enlace} to={enlaceMenu}>
              Ver el menú
            </Link>
          </div>
        )}

        {datos && ESTADOS_CONFIRMADOS.has(datos.estado) && (
          <section className={estilos.tarjeta} aria-live="polite">
            <h1 className={estilos.titulo}>¡Pedido #{datos.numero} confirmado!</h1>
            <p className={estilos.total}>
              Total <strong>{formatearPrecio(datos.total)}</strong>
            </p>
            <p>{AVISO_LISTO}</p>
          </section>
        )}

        {datos?.estado === 'Cancelada' && (
          <section className={estilos.tarjeta} aria-live="polite">
            <h1 className={estilos.titulo}>Pedido #{datos.numero} cancelado</h1>
            <Link className={estilos.enlace} to={enlaceMenu}>
              Ver el menú
            </Link>
          </section>
        )}

        {datos &&
          !ESTADOS_CONFIRMADOS.has(datos.estado) &&
          datos.estado !== 'PendienteConfirmacion' &&
          datos.estado !== 'Cancelada' && (
          <section className={estilos.tarjeta} aria-live="polite">
            <h1 className={estilos.titulo}>Pedido #{datos.numero}</h1>
            <p className={estilos.aviso}>{datos.estado === 'Expirada' ? PEDIDO_EXPIRADO : 'Este pedido ya no se puede confirmar'}</p>
            <Link className={estilos.enlace} to={enlaceMenu}>
              Ver el menú
            </Link>
          </section>
        )}

        {datos?.estado === 'PendienteConfirmacion' && (
          <section className={estilos.tarjeta}>
            <h1 className={estilos.titulo}>Pedido #{datos.numero} registrado</h1>
            <p className={estilos.total}>
              Total <strong>{formatearPrecio(datos.total)}</strong>
            </p>
            <p>Te enviamos un código de 4 dígitos al WhatsApp terminado en {datos.telefonoTerminacion}</p>
            {envioFallido && (
              <p role="alert" className={estilos.aviso}>
                {ENVIO_FALLIDO}
              </p>
            )}
            {codigoPrueba && (
              <p role="status" className={estilos.prueba}>
                Modo de pruebas: tu código es {codigoPrueba}
              </p>
            )}

            <form className={estilos.formulario} noValidate onSubmit={alConfirmar}>
              <label className={estilos.etiqueta} htmlFor="codigo-confirmacion">
                Código
              </label>
              <input
                id="codigo-confirmacion"
                className={estilos.campo}
                name="codigo"
                type="text"
                inputMode="numeric"
                autoComplete="one-time-code"
                pattern="[0-9]{4}"
                maxLength={4}
                value={codigo}
                aria-invalid={errorCodigo ? true : undefined}
                aria-describedby={errorCodigo ? 'codigo-error' : undefined}
                onChange={(e) => setCodigo(e.target.value)}
              />
              {errorCodigo && (
                <p id="codigo-error" role="alert" className={estilos.error}>
                  {errorCodigo}
                </p>
              )}
              <button className={estilos.boton} type="submit" disabled={confirmacion.isPending}>
                {confirmacion.isPending ? 'Confirmando…' : 'Confirmar pedido'}
              </button>
            </form>

            {sinReenvios ? (
              // 016/RF-17: sin reenvíos se explica el motivo (RF-10) en lugar de ofrecer el botón.
              <p role="status" className={estilos.error}>
                {SIN_REENVIOS}
              </p>
            ) : (
              <button
                type="button"
                className={estilos.reenviar}
                disabled={reenvio.isPending}
                onClick={() => reenvio.mutate()}
              >
                {verificacion ? `Reenviar código (te quedan ${verificacion.reenviosRestantes})` : 'Reenviar código'}
              </button>
            )}
            {errorReenvio && !(sinReenvios && errorReenvio === SIN_REENVIOS) && (
              <p role="alert" className={estilos.error}>
                {errorReenvio}
              </p>
            )}

            {preguntaCancelar ? (
              <div className={estilos.pregunta}>
                <p className={estilos.textoPregunta}>¿Seguro que quieres cancelar el pedido #{datos.numero}?</p>
                <div className={estilos.botonesPregunta}>
                  <button
                    type="button"
                    className={estilos.volver}
                    disabled={cancelacion.isPending}
                    onClick={() => setPreguntaCancelar(false)}
                  >
                    Volver
                  </button>
                  <button
                    type="button"
                    className={estilos.peligro}
                    disabled={cancelacion.isPending}
                    onClick={() => cancelacion.mutate()}
                  >
                    {cancelacion.isPending ? 'Cancelando…' : 'Sí, cancelar'}
                  </button>
                </div>
              </div>
            ) : (
              <button
                type="button"
                className={estilos.cancelar}
                onClick={() => {
                  setErrorCancelacion(null);
                  setPreguntaCancelar(true);
                }}
              >
                Cancelar pedido
              </button>
            )}
            {errorCancelacion && (
              <p role="alert" className={estilos.error}>
                {errorCancelacion}
              </p>
            )}

            {sucursal && (
              <p className={estilos.whatsApp}>
                {TIENES_PRISA}:{' '}
                <a href={enlaceWhatsApp(sucursal.whatsApp)} target="_blank" rel="noopener noreferrer">
                  {formatearWhatsApp(sucursal.whatsApp)}
                </a>
              </p>
            )}
          </section>
        )}
      </main>
      <PiePublico slug={slug} />
    </div>
  );
}
