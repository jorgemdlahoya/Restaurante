import { useState, type FormEvent } from 'react';
import { ErrorApi } from '../api/cliente';
import { CampoFormulario } from '../componentes/CampoFormulario';
import { crearVariante, editarVariante, type Variante } from './apiVariantes';
import estilos from './FormularioVariante.module.css';
import { mensajeDeError } from './mensajeError';
import { leerPrecio, MENSAJE_PRECIO } from './precio';

type Props = {
  slugRestaurante: string;
  token: string;
  platilloId: string;
  variante?: Variante;
  onGuardada(variante: Variante): void;
  onCancelar(): void;
};

const CAMPOS_CONOCIDOS = ['nombre', 'precio', 'sku'];

export function FormularioVariante({ slugRestaurante, token, platilloId, variante, onGuardada, onCancelar }: Props) {
  const [nombre, setNombre] = useState(variante?.nombre ?? '');
  const [precio, setPrecio] = useState(variante ? String(variante.precio) : '');
  const [sku, setSku] = useState(variante?.sku ?? '');
  const [errores, setErrores] = useState<Record<string, string[]>>({});
  const [errorGeneral, setErrorGeneral] = useState<string | null>(null);
  const [guardando, setGuardando] = useState(false);

  const titulo = variante ? `Editar ${variante.nombre}` : 'Nueva variante';

  async function guardar(evento: FormEvent) {
    evento.preventDefault();
    setErrorGeneral(null);
    const valor = leerPrecio(precio);
    if (valor === null) {
      setErrores({ precio: [MENSAJE_PRECIO] });
      return;
    }
    setErrores({});
    setGuardando(true);
    const datos = { nombre: nombre.trim(), precio: valor, sku: sku.trim() === '' ? null : sku.trim() };
    try {
      const guardada = variante
        ? await editarVariante(token, slugRestaurante, variante.id, datos)
        : await crearVariante(token, slugRestaurante, platilloId, datos);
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
          etiqueta="Precio"
          errores={errores.precio}
          inputMode="decimal"
          value={precio}
          onChange={(e) => setPrecio(e.target.value)}
        />
        <CampoFormulario
          etiqueta="SKU (opcional)"
          errores={errores.sku}
          value={sku}
          onChange={(e) => setSku(e.target.value)}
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
