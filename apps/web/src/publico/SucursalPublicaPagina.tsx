import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Link, Navigate, useNavigate, useOutletContext, useParams } from 'react-router';
import { ErrorApi } from '../api/cliente';
import type { Identidad } from '../restaurante/api';
import { claveDirectorio, obtenerDirectorio, type SucursalDirectorio } from './api';
import { claveMenu, obtenerMenu, type MenuPublico, type PlatilloPublico } from './apiMenu';
import { BarraTotal } from './BarraTotal';
import {
  agregarLinea,
  cambiarCantidadLinea,
  cantidadDePlatillo,
  claveLinea,
  conciliar,
  contarArticulos,
  guardarCarrito,
  leerCarrito,
  totalEnCentavos,
  type LineaCarrito,
} from './carrito';
import { ControlCantidad } from './ControlCantidad';
import { EncabezadoPublico } from './EncabezadoPublico';
import { MenuSucursal } from './MenuSucursal';
import { PanelElegir } from './PanelElegir';
import { PiePublico } from './PiePublico';
import estilos from './SucursalPublicaPagina.module.css';
import { enlaceWhatsApp, formatearWhatsApp } from './whatsApp';

export const ERROR_MENU = 'No se pudo cargar el menú. Inténtalo de nuevo.';
export const AVISO_QUITADOS = 'Algunos platillos ya no están disponibles y se quitaron de tu pedido.';
export const AVISO_TOPE = 'Llegaste al máximo de 99 de este platillo.';

type Configurable = Extract<PlatilloPublico, { tipo: 'configurable' }>;

/** Página pública de una sucursal activa (008) con su menú y el cotizador (012/RF-06 a RF-15). */
export function SucursalPublicaPagina() {
  const identidad = useOutletContext<Identidad>();
  const { sucursal: slugSucursal = '' } = useParams();
  const slug = identidad.slug;
  // Misma clave que la portada: al volver no se repite la petición.
  const consulta = useQuery({
    queryKey: claveDirectorio(slug),
    queryFn: () => obtenerDirectorio(slug),
    refetchInterval: 60_000,
  });

  const sucursal = consulta.data?.find((s) => s.slug === slugSucursal);
  const menu = useQuery({
    queryKey: claveMenu(slug, slugSucursal),
    queryFn: () => obtenerMenu(slug, slugSucursal),
    enabled: sucursal !== undefined,
    // Un solo reintento ante un fallo del servidor: el cliente ve pronto el aviso (y un 404 no se reintenta).
    retry: (fallos, error) => !(error instanceof ErrorApi && error.estado < 500) && fallos < 1,
  });

  const menuNoDisponible = menu.error instanceof ErrorApi && menu.error.estado === 404;
  if ((consulta.data && !sucursal) || menuNoDisponible) {
    return <Navigate replace to={`/r/${encodeURIComponent(slug)}`} state={{ sucursalNoDisponible: true }} />;
  }

  return (
    <div className={estilos.pagina}>
      <EncabezadoPublico identidad={identidad} />
      {consulta.isPending && (
        <main className={estilos.contenido}>
          <p>Cargando…</p>
        </main>
      )}
      {consulta.isError && !sucursal && (
        <main className={estilos.contenido}>
          <p role="alert" className={estilos.aviso}>
            No se pudo cargar la sucursal. Inténtalo de nuevo.
          </p>
          <Link to={`/r/${slug}`}>Ver todas las sucursales</Link>
        </main>
      )}
      {sucursal && (
        // La clave reinicia el carrito al cambiar de sucursal: cada una tiene el suyo (012/RF-14).
        <MenuConCotizador
          key={sucursal.slug}
          slug={slug}
          sucursal={sucursal}
          menu={menu.data}
          cargando={menu.isPending}
          error={menu.isError}
        />
      )}
    </div>
  );
}

type PropsCotizador = {
  slug: string;
  sucursal: SucursalDirectorio;
  menu: MenuPublico | undefined;
  cargando: boolean;
  error: boolean;
};

function MenuConCotizador({ slug, sucursal, menu, cargando, error }: PropsCotizador) {
  const navegar = useNavigate();
  const [carrito, setCarrito] = useState<LineaCarrito[]>(() => leerCarrito(slug, sucursal.slug));
  const [hayQuitados, setHayQuitados] = useState(false);
  const [eligiendo, setEligiendo] = useState<Configurable | null>(null);
  const [aviso99, setAviso99] = useState(false);

  // 013/RF-10: misma configuración suma (tope 99, con aviso); otra configuración es otra línea.
  function agregar(linea: LineaCarrito) {
    const { lineas: nuevas, recortada } = agregarLinea(carrito, linea);
    setCarrito(nuevas);
    guardarCarrito(slug, sucursal.slug, nuevas);
    setAviso99(recortada);
    setEligiendo(null);
  }

  // 012/RF-15 y 013/RF-13: lo que ya no está a la venta o no cumple las reglas se quita (y se guarda así) con un aviso.
  useEffect(() => {
    if (!menu) return;
    const { lineas, quitadas } = conciliar(carrito, menu);
    if (quitadas === 0) return;
    const vigente = lineas.map(({ varianteId, opcionIds, cantidad }) => ({ varianteId, opcionIds, cantidad }));
    guardarCarrito(slug, sucursal.slug, vigente);
    setCarrito(vigente);
    setHayQuitados(true);
  }, [carrito, menu, slug, sucursal.slug]);

  // Los platillos simples son una línea sin opciones: si aún no existe se agrega.
  function cambiar(varianteId: string, cantidad: number) {
    const clave = claveLinea(varianteId, []);
    const existe = carrito.some((l) => claveLinea(l.varianteId, l.opcionIds) === clave);
    const nuevo = existe
      ? cambiarCantidadLinea(carrito, clave, cantidad)
      : agregarLinea(carrito, { varianteId, opcionIds: [], cantidad }).lineas;
    setCarrito(nuevo);
    guardarCarrito(slug, sucursal.slug, nuevo);
  }

  const lineas = menu ? conciliar(carrito, menu).lineas : [];
  const articulos = contarArticulos(lineas);
  const cerrada = !sucursal.abierta;

  return (
    <>
      <main className={estilos.contenido}>
        <h1 className={estilos.titulo}>{sucursal.nombre}</h1>
        {cerrada && (
          <p role="status" className={estilos.aviso}>
            {sucursal.estado}
          </p>
        )}
        {hayQuitados && (
          <p role="status" className={estilos.aviso}>
            {AVISO_QUITADOS}
          </p>
        )}
        {cargando && <p>Cargando el menú…</p>}
        {error && (
          <p role="alert" className={estilos.aviso}>
            {ERROR_MENU}
          </p>
        )}
        {aviso99 && (
          <p role="status" className={estilos.aviso}>
            {AVISO_TOPE}
          </p>
        )}
        {menu && (
          <MenuSucursal
            menu={menu}
            accionConfigurable={(p) => {
              const enPedido = cantidadDePlatillo(lineas, p.id);
              return (
                <div className={estilos.accion}>
                  {enPedido > 0 && <span className={estilos.enPedido}>{enPedido} en tu pedido</span>}
                  <button
                    type="button"
                    className={estilos.elegir}
                    aria-label={`Elegir ${p.nombre}`}
                    onClick={() => setEligiendo(p)}
                  >
                    Elegir
                  </button>
                </div>
              );
            }}
            controles={(p) => (
              <ControlCantidad
                nombre={p.nombre}
                cantidad={cantidadDePlatillo(lineas, p.id)}
                deshabilitado={cerrada}
                onCambiar={(cantidad) => cambiar(p.varianteId, cantidad)}
              />
            )}
          />
        )}
        <p className={estilos.whatsApp}>
          <a href={enlaceWhatsApp(sucursal.whatsApp)} target="_blank" rel="noopener noreferrer">
            {formatearWhatsApp(sucursal.whatsApp)}
          </a>
        </p>
        <Link to={`/r/${slug}`}>Ver todas las sucursales</Link>
        <PiePublico slug={slug} />
      </main>
      {eligiendo && (
        <PanelElegir
          platillo={eligiendo}
          abierta={!cerrada}
          estadoSucursal={sucursal.estado}
          onAgregar={agregar}
          onCerrar={() => setEligiendo(null)}
        />
      )}
      {menu && (
        <BarraTotal
          totalCentavos={totalEnCentavos(lineas)}
          articulos={articulos}
          puedeContinuar={articulos > 0 && !cerrada}
          onContinuar={() =>
            navegar(`/r/${encodeURIComponent(slug)}/s/${encodeURIComponent(sucursal.slug)}/pedido`)
          }
        />
      )}
    </>
  );
}
