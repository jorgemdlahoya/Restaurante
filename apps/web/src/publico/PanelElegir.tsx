import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react';
import { formatearPrecio } from '../menu/precio';
import { textoRegla, tipoGrupo } from '../menu/reglaSeleccion';
import type { GrupoPublico, PlatilloPublico } from './apiMenu';
import { MAXIMO_POR_LINEA, type LineaCarrito } from './carrito';
import estilos from './PanelElegir.module.css';
import {
  alCambiarVariante,
  faltantes,
  gruposQueAplican,
  precioUnitarioCentavos,
  seleccionValida,
  textoCostoExtra,
} from './seleccion';

type Configurable = Extract<PlatilloPublico, { tipo: 'configurable' }>;

type Props = {
  platillo: Configurable;
  abierta: boolean;
  estadoSucursal: string;
  onAgregar(linea: LineaCarrito): void;
  onCerrar(): void;
};

const ENFOCABLES = 'button:not([disabled]), input:not([disabled]), [href], [tabindex]:not([tabindex="-1"])';

/** La variante más barata (la primera del orden del menú) queda preseleccionada (013/RF-05). */
function variantePorDefecto(p: Configurable): string {
  return [...p.variantes].sort((a, b) => a.precio - b.precio)[0]?.id ?? '';
}

/** Panel modal para elegir variante, opciones y cantidad de un platillo configurable (013/RF-05 a RF-10, RF-16). */
export function PanelElegir({ platillo, abierta, estadoSucursal, onAgregar, onCerrar }: Props) {
  const idTitulo = useId();
  const panel = useRef<HTMLDivElement>(null);
  const [varianteId, setVarianteId] = useState(() => variantePorDefecto(platillo));
  const [opcionIds, setOpcionIds] = useState<string[]>([]);
  const [cantidad, setCantidad] = useState(1);

  // Foco dentro del panel al abrir y de vuelta al botón que lo abrió al cerrar (RNF-03).
  useEffect(() => {
    const anterior = document.activeElement as HTMLElement | null;
    panel.current?.querySelector<HTMLElement>(ENFOCABLES)?.focus();
    return () => anterior?.focus();
  }, []);

  function alTeclear(e: KeyboardEvent<HTMLDivElement>) {
    if (e.key === 'Escape') {
      e.preventDefault();
      onCerrar();
      return;
    }
    if (e.key !== 'Tab' || !panel.current) return;
    const enfocables = [...panel.current.querySelectorAll<HTMLElement>(ENFOCABLES)];
    if (enfocables.length === 0) return;
    const primero = enfocables[0];
    const ultimo = enfocables[enfocables.length - 1];
    if (e.shiftKey && document.activeElement === primero) {
      e.preventDefault();
      ultimo.focus();
    } else if (!e.shiftKey && document.activeElement === ultimo) {
      e.preventDefault();
      primero.focus();
    }
  }

  function elegirVariante(id: string) {
    setOpcionIds((actuales) => alCambiarVariante(platillo, actuales, id));
    setVarianteId(id);
  }

  function alternarOpcion(grupo: GrupoPublico, opcionId: string, unica: boolean) {
    setOpcionIds((actuales) => {
      if (unica) {
        const sinGrupo = actuales.filter((id) => !grupo.opciones.some((o) => o.id === id));
        return [...sinGrupo, opcionId];
      }
      return actuales.includes(opcionId) ? actuales.filter((id) => id !== opcionId) : [...actuales, opcionId];
    });
  }

  const grupos = gruposQueAplican(platillo, varianteId);
  const valida = seleccionValida(platillo, varianteId, opcionIds);
  const totalCentavos = precioUnitarioCentavos(platillo, varianteId, opcionIds) * cantidad;

  return (
    <div className={estilos.fondo} onClick={onCerrar}>
      <div
        ref={panel}
        className={estilos.panel}
        role="dialog"
        aria-modal="true"
        aria-labelledby={idTitulo}
        onKeyDown={alTeclear}
        onClick={(e) => e.stopPropagation()}
      >
        <div className={estilos.cabecera}>
          <h2 id={idTitulo} className={estilos.titulo}>
            {platillo.nombre}
          </h2>
          <button type="button" className={estilos.cerrar} onClick={onCerrar}>
            Cerrar
          </button>
        </div>

        <div className={estilos.cuerpo}>
          {platillo.descripcion && <p className={estilos.descripcion}>{platillo.descripcion}</p>}
          {platillo.ingredientes.length > 0 && (
            <p className={estilos.descripcion}>Incluye: {platillo.ingredientes.join(', ')}</p>
          )}
          {!abierta && (
            <p role="status" className={estilos.aviso}>
              {estadoSucursal}
            </p>
          )}

          <fieldset className={estilos.grupo}>
            <legend className={estilos.leyenda}>Variante</legend>
            {platillo.variantes.map((v) => (
              <label key={v.id} className={estilos.opcion}>
                <input
                  type="radio"
                  name={`${idTitulo}-variante`}
                  checked={v.id === varianteId}
                  onChange={() => elegirVariante(v.id)}
                />
                <span className={estilos.nombreOpcion}>{v.nombre}</span>
                <span className={estilos.precioOpcion}>{formatearPrecio(v.precio)}</span>
              </label>
            ))}
          </fieldset>

          {grupos.map((g) => {
            const unica = g.minimo === 1 && g.maximo === 1;
            const elegidas = g.opciones.filter((o) => opcionIds.includes(o.id)).length;
            const lleno = elegidas >= g.maximo;
            const faltan = faltantes(g, opcionIds);
            return (
              <fieldset key={g.id} className={estilos.grupo}>
                <legend className={estilos.leyenda}>{g.nombre}</legend>
                <p className={estilos.regla}>
                  {tipoGrupo(g.minimo)} · {textoRegla(g.minimo, g.maximo)}
                  {faltan > 0 && <span className={estilos.faltan}> · Elige {faltan} más</span>}
                </p>
                {g.opciones.map((o) => {
                  const marcada = opcionIds.includes(o.id);
                  return (
                    <label key={o.id} className={estilos.opcion}>
                      <input
                        type={unica ? 'radio' : 'checkbox'}
                        name={unica ? `${idTitulo}-${g.id}` : undefined}
                        checked={marcada}
                        disabled={!unica && !marcada && lleno}
                        onChange={() => alternarOpcion(g, o.id, unica)}
                      />
                      <span className={estilos.nombreOpcion}>{o.nombre}</span>
                      {textoCostoExtra(o.precioExtra) && (
                        <span className={estilos.precioOpcion}>{textoCostoExtra(o.precioExtra)}</span>
                      )}
                    </label>
                  );
                })}
              </fieldset>
            );
          })}
        </div>

        <div className={estilos.pie}>
          <div className={estilos.cantidad}>
            <button
              type="button"
              className={estilos.botonCantidad}
              aria-label="Quitar uno"
              disabled={cantidad <= 1}
              onClick={() => setCantidad((c) => Math.max(1, c - 1))}
            >
              −
            </button>
            <span aria-live="polite">{cantidad}</span>
            <button
              type="button"
              className={estilos.botonCantidad}
              aria-label="Agregar uno"
              disabled={cantidad >= MAXIMO_POR_LINEA}
              onClick={() => setCantidad((c) => Math.min(MAXIMO_POR_LINEA, c + 1))}
            >
              +
            </button>
          </div>
          <strong className={estilos.total}>{formatearPrecio(totalCentavos / 100)}</strong>
          <button
            type="button"
            className={estilos.agregar}
            disabled={!valida || !abierta}
            onClick={() => onAgregar({ varianteId, opcionIds, cantidad })}
          >
            Agregar al pedido
          </button>
        </div>
      </div>
    </div>
  );
}
