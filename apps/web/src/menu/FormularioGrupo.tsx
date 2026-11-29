import { useState, type FormEvent } from 'react';
import { ErrorApi } from '../api/cliente';
import { CampoFormulario } from '../componentes/CampoFormulario';
import { crearGrupo, editarGrupo, type GrupoModificadores } from './apiModificadores';
import estilos from './FormularioGrupo.module.css';
import { mensajeDeError } from './mensajeError';
import { avisoUso, erroresRegla } from './reglaSeleccion';

type Props = {
  slugRestaurante: string;
  token: string;
  grupo?: GrupoModificadores;
  onGuardado(grupo: GrupoModificadores): void;
  onCancelar(): void;
};

const CAMPOS_CONOCIDOS = ['nombre', 'minimo', 'maximo'];

/** Alta y edición de un grupo de modificadores (009/RF-20). */
export function FormularioGrupo({ slugRestaurante, token, grupo, onGuardado, onCancelar }: Props) {
  const [nombre, setNombre] = useState(grupo?.nombre ?? '');
  const [minimo, setMinimo] = useState(grupo ? String(grupo.minimo) : '0');
  const [maximo, setMaximo] = useState(grupo ? String(grupo.maximo) : '1');
  const [errores, setErrores] = useState<Record<string, string[]>>({});
  const [errorGeneral, setErrorGeneral] = useState<string | null>(null);
  const [guardando, setGuardando] = useState(false);

  const titulo = grupo ? `Editar ${grupo.nombre}` : 'Nuevo grupo';

  async function guardar(evento: FormEvent) {
    evento.preventDefault();
    setErrorGeneral(null);
    const regla = erroresRegla(minimo, maximo);
    if (regla.minimo || regla.maximo) {
      const delCliente: Record<string, string[]> = {};
      if (regla.minimo) delCliente.minimo = [regla.minimo];
      if (regla.maximo) delCliente.maximo = [regla.maximo];
      setErrores(delCliente);
      return;
    }
    setErrores({});
    setGuardando(true);
    const datos = { nombre: nombre.trim(), minimo: Number(minimo.trim()), maximo: Number(maximo.trim()) };
    try {
      const guardado = grupo
        ? await editarGrupo(token, slugRestaurante, grupo.id, datos)
        : await crearGrupo(token, slugRestaurante, datos);
      onGuardado(guardado);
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
      {grupo && grupo.platillosQueLoUsan > 0 && (
        <p role="status" className={estilos.aviso}>
          {avisoUso(grupo.platillosQueLoUsan)}
        </p>
      )}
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
          etiqueta="Mínimo"
          errores={errores.minimo}
          inputMode="numeric"
          value={minimo}
          onChange={(e) => setMinimo(e.target.value)}
        />
        <CampoFormulario
          etiqueta="Máximo"
          errores={errores.maximo}
          inputMode="numeric"
          value={maximo}
          onChange={(e) => setMaximo(e.target.value)}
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
