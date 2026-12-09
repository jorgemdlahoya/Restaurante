import { useRef, useState, type FormEvent } from 'react';
import { ErrorApi } from '../api/cliente';
import { ErrorCambiosPedido, registrarPedido, type PedidoRegistrado } from './apiPedidos';
import type { LineaPedido } from './carrito';
import { erroresNombre, erroresTelefono } from './datosCliente';
import estilos from './FormularioPedido.module.css';

export const MENSAJE_SIN_CONSENTIMIENTO = 'Debes aceptar el Aviso de Privacidad';
export const MENSAJE_ERROR_ENVIO = 'No se pudo enviar el pedido. Inténtalo de nuevo.';

type Campo = 'nombre' | 'telefono' | 'consentimiento';
type Errores = Partial<Record<Campo, string>>;

type Props = {
  slug: string;
  sucursal: string;
  lineas: LineaPedido[];
  textoConsentimiento: string;
  onRegistrado: (pedido: PedidoRegistrado) => void;
  onCambios: (error: ErrorCambiosPedido) => void;
  onError: (mensaje: string) => void;
};

/**
 * UUID v4. `crypto.randomUUID` sólo existe en contextos seguros (HTTPS o localhost): fuera de ellos se arma
 * con `crypto.getRandomValues`, que sí está disponible.
 */
function generarClave(): string {
  if (typeof crypto.randomUUID === 'function') return crypto.randomUUID();
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

/**
 * Datos del cliente, consentimiento y envío del pedido (015/RF-13, RF-14, RF-16). La clave de idempotencia se crea
 * al montar y se conserva entre reintentos: un doble clic o un reintento no registran dos pedidos.
 */
export function FormularioPedido({ slug, sucursal, lineas, textoConsentimiento, onRegistrado, onCambios, onError }: Props) {
  // Inicialización perezosa: la clave se crea una sola vez, no en cada render.
  const [clave] = useState(generarClave);
  const enviandoRef = useRef(false);
  const [nombre, setNombre] = useState('');
  const [telefono, setTelefono] = useState('');
  const [consentimiento, setConsentimiento] = useState(false);
  const [errores, setErrores] = useState<Errores>({});
  const [enviando, setEnviando] = useState(false);

  function limpiar(campo: Campo) {
    setErrores((actuales) => {
      if (!actuales[campo]) return actuales;
      const { [campo]: _quitado, ...resto } = actuales;
      return resto;
    });
  }

  async function enviar(evento: FormEvent<HTMLFormElement>) {
    evento.preventDefault();
    if (enviandoRef.current) return;

    const locales: Errores = {};
    const errorNombre = erroresNombre(nombre);
    if (errorNombre) locales.nombre = errorNombre;
    const errorTelefono = erroresTelefono(telefono);
    if (errorTelefono) locales.telefono = errorTelefono;
    if (!consentimiento) locales.consentimiento = MENSAJE_SIN_CONSENTIMIENTO;
    setErrores(locales);
    if (Object.keys(locales).length > 0) return;

    enviandoRef.current = true;
    setEnviando(true);
    try {
      const pedido = await registrarPedido(slug, sucursal, {
        nombre,
        telefono,
        consentimiento,
        claveIdempotencia: clave,
        lineas,
      });
      onRegistrado(pedido);
    } catch (error) {
      if (error instanceof ErrorCambiosPedido) {
        onCambios(error);
      } else if (error instanceof ErrorApi && error.estado === 400 && Object.keys(error.errores).length > 0) {
        const delServidor: Errores = {};
        for (const campo of ['nombre', 'telefono', 'consentimiento'] as const) {
          const mensajes = error.errores[campo];
          if (mensajes?.length) delServidor[campo] = mensajes[0];
        }
        setErrores(delServidor);
        if (Object.keys(delServidor).length === 0) onError(MENSAJE_ERROR_ENVIO);
      } else if (error instanceof ErrorApi && error.estado < 500) {
        onError(error.detalle ?? error.titulo);
      } else {
        onError(MENSAJE_ERROR_ENVIO);
      }
    } finally {
      enviandoRef.current = false;
      setEnviando(false);
    }
  }

  return (
    <form className={estilos.formulario} noValidate onSubmit={enviar} aria-label="Tus datos">
      <h2 className={estilos.titulo}>Tus datos</h2>

      <div className={estilos.campo}>
        <label htmlFor="pedido-nombre">Nombre completo</label>
        <input
          id="pedido-nombre"
          name="nombre"
          type="text"
          autoComplete="name"
          required
          value={nombre}
          aria-invalid={errores.nombre ? true : undefined}
          aria-describedby={errores.nombre ? 'pedido-nombre-error' : undefined}
          onChange={(e) => {
            setNombre(e.target.value);
            limpiar('nombre');
          }}
        />
        {errores.nombre && (
          <p id="pedido-nombre-error" className={estilos.error}>
            {errores.nombre}
          </p>
        )}
      </div>

      <div className={estilos.campo}>
        <label htmlFor="pedido-telefono">Número de WhatsApp</label>
        <input
          id="pedido-telefono"
          name="telefono"
          type="tel"
          inputMode="tel"
          autoComplete="tel-national"
          required
          value={telefono}
          aria-invalid={errores.telefono ? true : undefined}
          aria-describedby={errores.telefono ? 'pedido-telefono-error' : undefined}
          onChange={(e) => {
            setTelefono(e.target.value);
            limpiar('telefono');
          }}
        />
        {errores.telefono && (
          <p id="pedido-telefono-error" className={estilos.error}>
            {errores.telefono}
          </p>
        )}
      </div>

      <div className={estilos.consentimiento}>
        <div className={estilos.casilla}>
          <input
            id="pedido-consentimiento"
            type="checkbox"
            checked={consentimiento}
            aria-invalid={errores.consentimiento ? true : undefined}
            aria-describedby={errores.consentimiento ? 'pedido-consentimiento-error' : undefined}
            onChange={(e) => {
              setConsentimiento(e.target.checked);
              limpiar('consentimiento');
            }}
          />
          <label htmlFor="pedido-consentimiento">{textoConsentimiento}</label>
        </div>
        <a
          className={estilos.enlaceAviso}
          href={`/r/${encodeURIComponent(slug)}/aviso-de-privacidad`}
          target="_blank"
          rel="noopener noreferrer"
        >
          Aviso de Privacidad
        </a>
        {errores.consentimiento && (
          <p id="pedido-consentimiento-error" className={estilos.error}>
            {errores.consentimiento}
          </p>
        )}
      </div>

      <button type="submit" className={estilos.enviar} disabled={enviando} aria-busy={enviando || undefined}>
        {enviando ? 'Enviando…' : 'Enviar pedido'}
      </button>
    </form>
  );
}
