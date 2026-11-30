import { useState, type FormEvent } from 'react';
import { ErrorApi } from '../api/cliente';
import { CampoFormulario } from '../componentes/CampoFormulario';
import { crearOpcion, editarOpcion, type Opcion } from './apiOpciones';
import estilos from './FormularioOpcion.module.css';
import { mensajeDeError } from './mensajeError';
import { leerPrecio } from './precio';

type Props = {
  slugRestaurante: string;
  token: string;
  grupoId: string;
  opcion?: Opcion;
  /** Orden propuesto en el alta (el siguiente al último). */
  ordenSugerido?: number;
  onGuardada(opcion: Opcion): void;
  onCancelar(): void;
};

export const MENSAJE_COSTO_EXTRA = 'El costo extra debe ser un número de 0 a 99,999.99 con hasta 2 decimales';
export const MENSAJE_ORDEN = 'El orden debe ser un entero mayor o igual que 1';

const CAMPOS_CONOCIDOS = ['nombre', 'precioExtra', 'orden'];
const ORDEN_MAXIMO = 2_147_483_647;

/** Un entero de 1 en adelante (cabe en un `int` del servidor); cualquier otro texto da `null`. */
export function leerOrden(texto: string): number | null {
  const limpio = texto.trim();
  if (!/^\d+$/.test(limpio)) return null;
  const valor = Number(limpio);
  return valor >= 1 && valor <= ORDEN_MAXIMO ? valor : null;
}

/** Alta y edición de una opción de un grupo de modificadores (011/RF-16). */
export function FormularioOpcion({ slugRestaurante, token, grupoId, opcion, ordenSugerido, onGuardada, onCancelar }: Props) {
  const [nombre, setNombre] = useState(opcion?.nombre ?? '');
  const [precioExtra, setPrecioExtra] = useState(opcion ? String(opcion.precioExtra) : '0');
  const [orden, setOrden] = useState(String(opcion?.orden ?? ordenSugerido ?? 1));
  const [errores, setErrores] = useState<Record<string, string[]>>({});
  const [errorGeneral, setErrorGeneral] = useState<string | null>(null);
  const [guardando, setGuardando] = useState(false);

  const titulo = opcion ? `Editar ${opcion.nombre}` : 'Nueva opción';

  async function guardar(evento: FormEvent) {
    evento.preventDefault();
    setErrorGeneral(null);
    // 011/RF-16: costo y orden se validan aquí; nunca se redondea un costo con más de 2 decimales.
    const costo = leerPrecio(precioExtra);
    const posicion = leerOrden(orden);
    if (costo === null || posicion === null) {
      const delCliente: Record<string, string[]> = {};
      if (costo === null) delCliente.precioExtra = [MENSAJE_COSTO_EXTRA];
      if (posicion === null) delCliente.orden = [MENSAJE_ORDEN];
      setErrores(delCliente);
      return;
    }
    setErrores({});
    setGuardando(true);
    const datos = { nombre: nombre.trim(), precioExtra: costo, orden: posicion };
    try {
      const guardada = opcion
        ? await editarOpcion(token, slugRestaurante, opcion.id, datos)
        : await crearOpcion(token, slugRestaurante, grupoId, datos);
      onGuardada(guardada);
    } catch (e) {
      const hayCampoConocido = e instanceof ErrorApi && Object.keys(e.errores).some((c) => CAMPOS_CONOCIDOS.includes(c));
      if (e instanceof ErrorApi && (e.estado === 400 || e.estado === 409) && hayCampoConocido) {
        setErrores(e.errores);
      } else {
        const alternativo = e instanceof ErrorApi ? (e.detalle ?? e.titulo) : 'No se pudo guardar. Inténtalo de nuevo.';
        setErrorGeneral(mensajeDeError(e, alternativo));
      }
    } finally {
      setGuardando(false);
    }
  }

  return (
    <form className={estilos.formulario} aria-label={titulo} onSubmit={guardar} noValidate>
      <h2 className={estilos.titulo}>{titulo}</h2>
      {errorGeneral && (
        <p role="alert" className={estilos.alerta}>
          {errorGeneral}
        </p>
      )}
      <div className={estilos.campos}>
        <div>
          <CampoFormulario etiqueta="Nombre" errores={errores.nombre} value={nombre} onChange={(e) => setNombre(e.target.value)} />
          <p className={estilos.contador}>{nombre.trim().length}/24</p>
        </div>
        <CampoFormulario
          etiqueta="Costo extra"
          errores={errores.precioExtra}
          inputMode="decimal"
          value={precioExtra}
          onChange={(e) => setPrecioExtra(e.target.value)}
        />
        <CampoFormulario
          etiqueta="Orden"
          errores={errores.orden}
          inputMode="numeric"
          value={orden}
          onChange={(e) => setOrden(e.target.value)}
        />
      </div>
      <div className={estilos.acciones}>
        <button type="button" className={estilos.secundario} onClick={onCancelar}>
          Cancelar
        </button>
        <button type="submit" className={estilos.principal} disabled={guardando}>
          Guardar
        </button>
      </div>
    </form>
  );
}
