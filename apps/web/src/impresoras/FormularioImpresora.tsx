import { useId, useState, type FormEvent } from 'react';
import { ErrorApi } from '../api/cliente';
import { mensajeDeError } from '../menu/mensajeError';
import { ESTACIONES, type AnchoPapel, type DatosImpresora, type Estacion } from './api';
import estilos from './ImpresorasPagina.module.css';

const VALORES_INICIALES: DatosImpresora = { nombre: '', ancho: 58, estaciones: [...ESTACIONES] };

/** Errores del 400 por campo, sin distinguir mayúsculas en la clave ("nombre" o "Nombre"). */
function erroresDe(error: unknown, campo: string): string[] {
  if (!(error instanceof ErrorApi)) return [];
  const clave = Object.keys(error.errores).find((k) => k.toLowerCase() === campo);
  return clave ? error.errores[clave] : [];
}

/** Alta y edición de una impresora (021/RF-09): nombre, ancho de papel y estaciones. */
export function FormularioImpresora({
  inicial,
  guardando,
  error,
  onGuardar,
  onCancelar,
}: {
  inicial?: DatosImpresora;
  guardando: boolean;
  error: unknown;
  onGuardar: (datos: DatosImpresora) => void;
  onCancelar: () => void;
}) {
  const id = useId();
  const [datos, setDatos] = useState<DatosImpresora>(inicial ?? VALORES_INICIALES);
  const [sinEstaciones, setSinEstaciones] = useState(false);

  function enviar(e: FormEvent) {
    e.preventDefault();
    if (datos.estaciones.length === 0) {
      setSinEstaciones(true);
      return;
    }
    setSinEstaciones(false);
    onGuardar({ ...datos, nombre: datos.nombre.trim() });
  }

  function alternarEstacion(estacion: Estacion, marcada: boolean) {
    setDatos((d) => ({
      ...d,
      estaciones: ESTACIONES.filter((x) => (x === estacion ? marcada : d.estaciones.includes(x))),
    }));
  }

  const erroresNombre = erroresDe(error, 'nombre');
  const erroresAncho = erroresDe(error, 'ancho');
  const erroresEstaciones = sinEstaciones ? ['Elige al menos una estación.'] : erroresDe(error, 'estaciones');
  const conflicto = error instanceof ErrorApi && error.estado === 409 ? error.detalle ?? error.titulo : null;
  const otroError =
    error && !(error instanceof ErrorApi && (error.estado === 400 || error.estado === 409))
      ? mensajeDeError(error, 'No se pudo guardar la impresora.')
      : null;

  return (
    <form className={estilos.formulario} onSubmit={enviar} noValidate>
      <div className={estilos.campo}>
        <label htmlFor={`${id}-nombre`}>Nombre</label>
        <input
          id={`${id}-nombre`}
          value={datos.nombre}
          maxLength={60}
          aria-invalid={erroresNombre.length > 0 || conflicto !== null}
          aria-describedby={`${id}-nombre-error`}
          onChange={(e) => setDatos((d) => ({ ...d, nombre: e.target.value }))}
        />
        <span id={`${id}-nombre-error`} className={estilos.error}>
          {conflicto ?? erroresNombre.join(' ')}
        </span>
      </div>

      <fieldset className={estilos.grupo}>
        <legend>Ancho de papel</legend>
        {([58, 80] as AnchoPapel[]).map((ancho) => (
          <label key={ancho} className={estilos.opcion}>
            <input
              type="radio"
              name={`${id}-ancho`}
              checked={datos.ancho === ancho}
              onChange={() => setDatos((d) => ({ ...d, ancho }))}
            />
            {ancho} mm
          </label>
        ))}
        {erroresAncho.length > 0 && <span className={estilos.error}>{erroresAncho.join(' ')}</span>}
      </fieldset>

      <fieldset className={estilos.grupo}>
        <legend>Estaciones</legend>
        {ESTACIONES.map((estacion) => (
          <label key={estacion} className={estilos.opcion}>
            <input
              type="checkbox"
              checked={datos.estaciones.includes(estacion)}
              onChange={(e) => alternarEstacion(estacion, e.target.checked)}
            />
            {estacion}
          </label>
        ))}
        {erroresEstaciones.length > 0 && <span className={estilos.error}>{erroresEstaciones.join(' ')}</span>}
      </fieldset>

      {otroError && <p role="alert">{otroError}</p>}

      <div className={estilos.botones}>
        <button type="button" className={estilos.secundario} disabled={guardando} onClick={onCancelar}>
          Cancelar
        </button>
        <button type="submit" className={estilos.primario} disabled={guardando}>
          Guardar
        </button>
      </div>
    </form>
  );
}
